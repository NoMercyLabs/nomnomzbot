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

using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using NomNomzBot.Application.Abstractions.Auth;

namespace NomNomzBot.Infrastructure.Platform.Auth;

/// <summary>
/// Mints and validates the platform access JWT (identity-auth §3.2, §9). HS256 is the default on the
/// single-user self-host path; setting <c>Jwt:Algorithm</c> to <c>RS256</c>/<c>ES256</c> selects asymmetric
/// signing for the federation/SSO path — same interface, the impl picks the key. <c>sub</c> = internal user
/// Guid; <c>tenant</c> = resolved channel; <c>sid</c> = session id. Refresh tokens are opaque random values
/// minted by <see cref="GenerateRefreshTokenValue"/>; the caller hashes and persists them.
/// </summary>
public sealed class JwtTokenService : IJwtTokenService
{
    /// <summary>The resolved tenant (channel) the access token is scoped to.</summary>
    public const string TenantClaim = "tenant";

    /// <summary>The auth-session id the access token belongs to.</summary>
    public const string SessionClaim = "sid";

    /// <summary>
    /// The operator ACTING AS the subject on an impersonation token (RFC 8693 <c>act</c>). Purely
    /// informational — NO authorization path may read it, so an impersonation token grants exactly the
    /// impersonated user's access, never the operator's.
    /// </summary>
    public const string ActorClaim = "act";

    private readonly string _issuer;
    private readonly string _audience;
    private readonly TimeSpan _expiration;
    private readonly TimeProvider _timeProvider;
    private readonly SigningCredentials _signingCredentials;
    private readonly TokenValidationParameters _validationParameters;

    public JwtTokenService(IConfiguration configuration, TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
        IConfigurationSection jwtSection = configuration.GetSection("Jwt");
        _issuer = jwtSection["Issuer"] ?? "nomnomzbot";
        _audience = jwtSection["Audience"] ?? "nomnomzbot";
        _expiration = TimeSpan.FromMinutes(
            double.Parse(jwtSection["ExpiryMinutes"] ?? jwtSection["ExpirationMinutes"] ?? "60")
        );

        string algorithm = jwtSection["Algorithm"]?.ToUpperInvariant() ?? "HS256";
        (_signingCredentials, SecurityKey validationKey) = algorithm switch
        {
            "RS256" or "ES256" => BuildAsymmetric(jwtSection, algorithm),
            _ => BuildSymmetric(jwtSection),
        };

        // Pinned to the single algorithm THIS instance signs with (S098b) — without ValidAlgorithms, the
        // handler accepts any algorithm compatible with the key type (e.g. a token forged with a different
        // HMAC variant against the same secret), an alg-confusion surface the missing pin left open.
        _validationParameters = new()
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = validationKey,
            ValidAlgorithms = [_signingCredentials.Algorithm],
            ValidateIssuer = true,
            ValidIssuer = _issuer,
            ValidateAudience = true,
            ValidAudience = _audience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
        };
    }

    public string GenerateAccessToken(
        Guid userId,
        string username,
        Guid? broadcasterId,
        Guid sessionId,
        IEnumerable<string>? roles = null,
        string? idp = null,
        string? actorUserId = null,
        DateTime? maxExpiresAt = null
    )
    {
        List<Claim> claims =
        [
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Name, username),
            new(SessionClaim, sessionId.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(
                JwtRegisteredClaimNames.Iat,
                _timeProvider.GetUtcNow().ToUnixTimeSeconds().ToString(),
                ClaimValueTypes.Integer64
            ),
        ];

        if (broadcasterId is { } tenant)
            claims.Add(new(TenantClaim, tenant.ToString()));

        if (roles is not null)
            foreach (string role in roles)
                claims.Add(new(ClaimTypes.Role, role));

        // The login provider this session authenticated with (platform-identity §3.3).
        if (!string.IsNullOrEmpty(idp))
            claims.Add(new("idp", idp));

        // Act-as (impersonation): the operator behind the token, by id only. Non-authoritative — read for the
        // audit trail and to end the session, never for access. The roles/sub above stay the impersonated
        // user's; the operator's name is deliberately absent, since the token lives in the acting browser.
        if (!string.IsNullOrEmpty(actorUserId))
            claims.Add(new(ActorClaim, actorUserId));

        DateTime defaultExpiry = _timeProvider.GetUtcNow().UtcDateTime.Add(_expiration);
        DateTime expires = maxExpiresAt is { } cap && cap < defaultExpiry ? cap : defaultExpiry;

        SecurityTokenDescriptor descriptor = new()
        {
            Issuer = _issuer,
            Audience = _audience,
            Subject = new ClaimsIdentity(claims.Select(ToWireClaim)),
            Expires = expires,
            SigningCredentials = _signingCredentials,
        };

        return new Microsoft.IdentityModel.JsonWebTokens.JsonWebTokenHandler().CreateToken(
            descriptor
        );
    }

    // JsonWebTokenHandler writes claim types verbatim; the old JwtSecurityTokenHandler shortened the
    // well-known URI types (nameid, unique_name, role). Keep the same wire names.
    private static Claim ToWireClaim(Claim claim)
    {
        if (
            !JwtSecurityTokenHandler.DefaultOutboundClaimTypeMap.TryGetValue(
                claim.Type,
                out string? wireType
            )
        )
            return claim;

        return new Claim(wireType, claim.Value, claim.ValueType);
    }

    public string GenerateRefreshTokenValue() =>
        Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    public ClaimsPrincipal? ValidateAccessToken(string token)
    {
        try
        {
            return new JwtSecurityTokenHandler().ValidateToken(token, _validationParameters, out _);
        }
        catch (Exception)
        {
            return null;
        }
    }

    public TokenValidationParameters GetValidationParameters() => _validationParameters;

    private static (SigningCredentials, SecurityKey) BuildSymmetric(IConfigurationSection jwt)
    {
        byte[] key = Encoding.UTF8.GetBytes(
            jwt["Secret"]
                ?? jwt["Key"]
                ?? throw new InvalidOperationException("JWT Secret is not configured.")
        );
        SymmetricSecurityKey securityKey = new(key);
        return (new(securityKey, SecurityAlgorithms.HmacSha256), securityKey);
    }

    private static (SigningCredentials, SecurityKey) BuildAsymmetric(
        IConfigurationSection jwt,
        string algorithm
    )
    {
        string privatePem =
            jwt["PrivateKeyPem"]
            ?? throw new InvalidOperationException(
                "JWT asymmetric signing requires Jwt:PrivateKeyPem."
            );

        if (algorithm == "ES256")
        {
            ECDsa ecdsa = ECDsa.Create();
            ecdsa.ImportFromPem(privatePem);
            ECDsaSecurityKey key = new(ecdsa);
            return (new(key, SecurityAlgorithms.EcdsaSha256), key);
        }

        RSA rsa = RSA.Create();
        rsa.ImportFromPem(privatePem);
        RsaSecurityKey rsaKey = new(rsa);
        return (new(rsaKey, SecurityAlgorithms.RsaSha256), rsaKey);
    }
}
