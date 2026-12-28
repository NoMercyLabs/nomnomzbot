// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

using System.Security.Claims;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using NomNomzBot.Infrastructure.Platform.Auth;

namespace NomNomzBot.Infrastructure.Tests.Platform.Auth;

/// <summary>
/// Proves the access-JWT contract (identity-auth §3.2, §9): the HS256 default path mints a token carrying
/// the internal user Guid (<c>sub</c>), the resolved tenant (<c>tenant</c>) and session (<c>sid</c>) claims,
/// and validation accepts a good token but rejects a tampered signature, a wrong key/issuer/audience, and
/// an expired token. Opaque refresh-token values are random and non-JWT.
/// </summary>
public class JwtTokenServiceTests
{
    private static readonly Guid UserId = Guid.Parse("0192a000-0000-7000-8000-0000000000a1");
    private static readonly Guid TenantId = Guid.Parse("0192a000-0000-7000-8000-0000000000b2");
    private static readonly Guid SessionId = Guid.Parse("0192a000-0000-7000-8000-0000000000c3");

    private static JwtTokenService Create(
        string key = "super-secret-key-that-is-at-least-32-bytes-long!",
        string issuer = "TestIssuer",
        string audience = "TestAudience",
        string expirationMinutes = "60",
        TimeProvider? timeProvider = null
    )
    {
        IConfigurationRoot config = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    { "Jwt:Secret", key },
                    { "Jwt:Issuer", issuer },
                    { "Jwt:Audience", audience },
                    { "Jwt:ExpiryMinutes", expirationMinutes },
                }
            )
            .Build();

        return new(config, timeProvider ?? TimeProvider.System);
    }

    // ─── GenerateAccessToken ──────────────────────────────────────────────────

    [Fact]
    public void GenerateAccessToken_ProducesAThreePartToken()
    {
        JwtTokenService svc = Create();
        string token = svc.GenerateAccessToken(UserId, "alice", TenantId, SessionId);

        token.Split('.').Should().HaveCount(3);
    }

    [Fact]
    public async Task GenerateAccessToken_EmbedsSubTenantAndSessionClaims()
    {
        JwtTokenService svc = Create();
        string token = svc.GenerateAccessToken(UserId, "alice", TenantId, SessionId);

        ClaimsPrincipal principal = (await svc.ValidateAccessTokenAsync(token))!;

        principal.FindFirstValue(ClaimTypes.NameIdentifier).Should().Be(UserId.ToString());
        principal.FindFirstValue(ClaimTypes.Name).Should().Be("alice");
        principal.FindFirstValue(JwtTokenService.TenantClaim).Should().Be(TenantId.ToString());
        principal.FindFirstValue(JwtTokenService.SessionClaim).Should().Be(SessionId.ToString());
    }

    [Fact]
    public async Task GenerateAccessToken_NoTenant_OmitsTenantClaim()
    {
        JwtTokenService svc = Create();
        string token = svc.GenerateAccessToken(UserId, "alice", broadcasterId: null, SessionId);

        ClaimsPrincipal principal = (await svc.ValidateAccessTokenAsync(token))!;
        principal.FindFirst(JwtTokenService.TenantClaim).Should().BeNull();
    }

    [Fact]
    public async Task GenerateAccessToken_WithRoles_EmbedsRoleClaims()
    {
        JwtTokenService svc = Create();
        string token = svc.GenerateAccessToken(
            UserId,
            "alice",
            TenantId,
            SessionId,
            ["user", "admin"]
        );

        ClaimsPrincipal principal = (await svc.ValidateAccessTokenAsync(token))!;
        principal.FindAll(ClaimTypes.Role).Select(c => c.Value).Should().Contain(["user", "admin"]);
    }

    [Fact]
    public void GenerateAccessToken_WithIdp_EmbedsIdpClaim()
    {
        JwtTokenService svc = Create();
        string token = svc.GenerateAccessToken(
            UserId,
            "alice",
            TenantId,
            SessionId,
            roles: null,
            idp: "twitch"
        );

        // Assert the raw wire claim (ValidateAccessTokenAsync remaps the "idp" short name to a URI).
        JsonWebToken jwt = new JsonWebTokenHandler().ReadJsonWebToken(token);
        jwt.Claims.Should().ContainSingle(c => c.Type == "idp").Which.Value.Should().Be("twitch");
    }

    [Fact]
    public void GenerateAccessToken_NoIdp_OmitsIdpClaim()
    {
        JwtTokenService svc = Create();
        string token = svc.GenerateAccessToken(UserId, "alice", TenantId, SessionId);

        JsonWebToken jwt = new JsonWebTokenHandler().ReadJsonWebToken(token);
        jwt.Claims.Should().NotContain(c => c.Type == "idp");
    }

    [Fact]
    public async Task GenerateAccessToken_ForImpersonation_EmbedsActClaims_AndKeepsTheTargetsRoles()
    {
        JwtTokenService svc = Create();

        // Minted for a NON-admin TARGET (roles = ["user"]) while an admin operator acts as them.
        string token = svc.GenerateAccessToken(
            UserId,
            "target-user",
            TenantId,
            SessionId,
            roles: ["user"],
            idp: "twitch",
            actorUserId: "admin-operator-id"
        );

        // Read the raw wire claims (ValidateAccessTokenAsync may remap short names for role/sub).
        JsonWebToken jwt = new JsonWebTokenHandler().ReadJsonWebToken(token);
        jwt.Claims.Should()
            .ContainSingle(c => c.Type == JwtTokenService.ActorClaim)
            .Which.Value.Should()
            .Be("admin-operator-id");
        // The operator rides by id alone: the act-as token carries exactly one claim type more than the same
        // user's own token — no operator name for the acting browser to show.
        string ownToken = svc.GenerateAccessToken(
            UserId,
            "target-user",
            TenantId,
            SessionId,
            roles: ["user"],
            idp: "twitch"
        );
        HashSet<string> ownTypes =
        [
            .. new JsonWebTokenHandler().ReadJsonWebToken(ownToken).Claims.Select(c => c.Type),
        ];
        HashSet<string> actAsTypes = [.. jwt.Claims.Select(c => c.Type)];
        actAsTypes.Except(ownTypes).Should().BeEquivalentTo([JwtTokenService.ActorClaim]);

        // The role claims are the TARGET's — the operator's `admin` role never leaks onto the token.
        ClaimsPrincipal principal = (await svc.ValidateAccessTokenAsync(token))!;
        List<string> roles = [.. principal.FindAll(ClaimTypes.Role).Select(c => c.Value)];
        roles.Should().ContainSingle().Which.Should().Be("user");
        roles.Should().NotContain("admin");
    }

    [Fact]
    public void GenerateAccessToken_NoActor_OmitsActClaims()
    {
        JwtTokenService svc = Create();
        string token = svc.GenerateAccessToken(UserId, "alice", TenantId, SessionId);

        JsonWebToken jwt = new JsonWebTokenHandler().ReadJsonWebToken(token);
        jwt.Claims.Should().NotContain(c => c.Type == JwtTokenService.ActorClaim);
    }

    [Fact]
    public void GenerateAccessToken_DistinctCalls_DifferByJti()
    {
        JwtTokenService svc = Create();
        string a = svc.GenerateAccessToken(UserId, "alice", TenantId, SessionId);
        string b = svc.GenerateAccessToken(UserId, "alice", TenantId, SessionId);

        a.Should().NotBe(b);
    }

    // ─── GenerateRefreshTokenValue ────────────────────────────────────────────

    [Fact]
    public void GenerateRefreshTokenValue_IsRandomAndNotAJwt()
    {
        JwtTokenService svc = Create();
        string a = svc.GenerateRefreshTokenValue();
        string b = svc.GenerateRefreshTokenValue();

        a.Should().NotBeNullOrEmpty();
        a.Should().NotBe(b, "refresh values are cryptographically random, not self-describing");
        a.Split('.').Should().NotHaveCount(3, "the refresh value is opaque, not a JWT");
    }

    // ─── ValidateAccessToken ──────────────────────────────────────────────────

    [Fact]
    public async Task ValidateAccessToken_GoodToken_ReturnsPrincipal()
    {
        JwtTokenService svc = Create();
        string token = svc.GenerateAccessToken(UserId, "alice", TenantId, SessionId);

        (await svc.ValidateAccessTokenAsync(token)).Should().NotBeNull();
    }

    [Fact]
    public async Task ValidateAccessToken_TamperedSignature_ReturnsNull()
    {
        JwtTokenService svc = Create();
        string token = svc.GenerateAccessToken(UserId, "alice", TenantId, SessionId);
        string[] parts = token.Split('.');
        string tampered = $"{parts[0]}.{parts[1]}.INVALIDSIGNATURE";

        (await svc.ValidateAccessTokenAsync(tampered)).Should().BeNull();
    }

    [Fact]
    public async Task ValidateAccessToken_WrongKey_ReturnsNull()
    {
        JwtTokenService signer = Create(key: "super-secret-key-that-is-at-least-32-bytes-long!");
        JwtTokenService verifier = Create(key: "different-key-that-is-at-least-32-bytes-long-x!");

        string token = signer.GenerateAccessToken(UserId, "alice", TenantId, SessionId);
        (await verifier.ValidateAccessTokenAsync(token)).Should().BeNull();
    }

    [Fact]
    public async Task ValidateAccessToken_WrongIssuer_ReturnsNull()
    {
        JwtTokenService signer = Create(issuer: "Issuer1");
        JwtTokenService verifier = Create(issuer: "Issuer2");

        string token = signer.GenerateAccessToken(UserId, "alice", TenantId, SessionId);
        (await verifier.ValidateAccessTokenAsync(token)).Should().BeNull();
    }

    [Fact]
    public async Task ValidateAccessToken_WrongAudience_ReturnsNull()
    {
        JwtTokenService signer = Create(audience: "Audience1");
        JwtTokenService verifier = Create(audience: "Audience2");

        string token = signer.GenerateAccessToken(UserId, "alice", TenantId, SessionId);
        (await verifier.ValidateAccessTokenAsync(token)).Should().BeNull();
    }

    [Fact]
    public async Task ValidateAccessToken_ExpiredToken_ReturnsNull()
    {
        // Mint the token with a clock set well in the past so its `exp` is already behind real-time
        // (and behind the validator's 1-minute clock skew). The handler validates lifetime against the
        // real wall clock, so an already-expired token must be rejected.
        FakeTimeProvider pastClock = new(DateTimeOffset.UtcNow.AddHours(-2));
        JwtTokenService svc = Create(expirationMinutes: "5", timeProvider: pastClock);

        string expiredToken = svc.GenerateAccessToken(UserId, "alice", TenantId, SessionId);

        (await svc.ValidateAccessTokenAsync(expiredToken)).Should().BeNull();
    }

    [Fact]
    public async Task ValidateAccessToken_EmptyOrGarbage_ReturnsNull()
    {
        JwtTokenService svc = Create();
        (await svc.ValidateAccessTokenAsync(string.Empty)).Should().BeNull();
        (await svc.ValidateAccessTokenAsync("not.a.valid.token")).Should().BeNull();
        (await svc.ValidateAccessTokenAsync("not-a.jwt")).Should().BeNull();
        (await svc.ValidateAccessTokenAsync("%%%.%%%.%%%")).Should().BeNull();
    }

    // ─── GetValidationParameters — algorithm pinning (S098b) ───────────────────

    [Fact]
    public void GetValidationParameters_PinsValidAlgorithmsToHmacSha256()
    {
        JwtTokenService svc = Create();

        svc.GetValidationParameters()
            .ValidAlgorithms.Should()
            .BeEquivalentTo([SecurityAlgorithms.HmacSha256]);
    }

    [Fact]
    public async Task ValidateAccessToken_TokenSignedWithDifferentAlgorithm_UnderTheSameKey_IsRejected()
    {
        // Same secret, but the token is minted with HS384 instead of the HS256 the service is pinned to.
        // Without a ValidAlgorithms pin, a symmetric key of sufficient length validates under either
        // algorithm — the pin is the only thing standing between this and an accepted cross-algorithm token.
        const string sharedSecret = "super-secret-key-that-is-at-least-32-bytes-long!";
        JwtTokenService svc = Create(key: sharedSecret);

        SymmetricSecurityKey key = new(Encoding.UTF8.GetBytes(sharedSecret));
        SecurityTokenDescriptor descriptor = new()
        {
            Issuer = "TestIssuer",
            Audience = "TestAudience",
            Subject = new ClaimsIdentity([new(ClaimTypes.NameIdentifier, UserId.ToString())]),
            Expires = DateTime.UtcNow.AddMinutes(60),
            SigningCredentials = new(key, SecurityAlgorithms.HmacSha384),
        };
        string hs384Token = new JsonWebTokenHandler().CreateToken(descriptor);

        (await svc.ValidateAccessTokenAsync(hs384Token)).Should().BeNull();
    }
}
