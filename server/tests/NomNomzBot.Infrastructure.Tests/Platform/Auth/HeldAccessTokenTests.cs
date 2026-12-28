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
using System.Text.Json.Nodes;
using FluentAssertions;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Platform.Auth;

/// <summary>
/// The check of a token that this release did not make itself: one that somebody already holds stays good, with
/// every claim under the name the code reads, and a forged or ended one is refused.
/// </summary>
public sealed class HeldAccessTokenTests
{
    private static readonly TimeSpan HalfAnHour = TimeSpan.FromMinutes(30);

    [Fact]
    public async Task A_token_made_before_this_release_is_accepted_with_every_claim_it_carries()
    {
        // The claim names earlier releases wrote: long names for user, name and role, short for the rest.
        JsonObject payload = HandSignedJwt.Payload(HalfAnHour);
        payload[ClaimTypes.NameIdentifier] = "user-1";
        payload[ClaimTypes.Name] = "alice";
        payload[ClaimTypes.Role] = new JsonArray("user", "admin");
        payload["sid"] = "session-1";
        payload["tenant"] = "tenant-1";
        payload["act"] = "operator-1";

        ClaimsPrincipal? principal = await PlatformAdminServiceTests
            .Jwt()
            .ValidateAccessTokenAsync(HandSignedJwt.Sign(payload));

        principal.Should().NotBeNull("a release signs nobody out");
        principal!.Identity!.IsAuthenticated.Should().BeTrue();
        principal.Identity.Name.Should().Be("alice");
        principal.IsInRole("admin").Should().BeTrue();
        principal.FindFirstValue(ClaimTypes.NameIdentifier).Should().Be("user-1");
        principal
            .FindAll(ClaimTypes.Role)
            .Select(claim => claim.Value)
            .Should()
            .Equal("user", "admin");
        principal.FindFirstValue(JwtTokenService.SessionClaim).Should().Be("session-1");
        principal.FindFirstValue(JwtTokenService.TenantClaim).Should().Be("tenant-1");
        principal.FindFirstValue(JwtTokenService.ActorClaim).Should().Be("operator-1");
    }

    [Fact]
    public async Task Short_claim_names_arrive_under_the_long_names_the_code_reads()
    {
        JsonObject payload = HandSignedJwt.Payload(HalfAnHour);
        payload["sub"] = "user-1";
        payload["unique_name"] = "alice";
        payload["role"] = "user";
        payload["idp"] = "twitch";

        ClaimsPrincipal principal = (
            await PlatformAdminServiceTests
                .Jwt()
                .ValidateAccessTokenAsync(HandSignedJwt.Sign(payload))
        )!;

        principal.FindFirstValue(ClaimTypes.NameIdentifier).Should().Be("user-1");
        principal.FindFirstValue(ClaimTypes.Name).Should().Be("alice");
        principal.FindFirstValue(ClaimTypes.Role).Should().Be("user");
        principal
            .FindFirstValue("http://schemas.microsoft.com/identity/claims/identityprovider")
            .Should()
            .Be("twitch");
        principal.FindFirst("sub").Should().BeNull("a mapped claim is not there twice");
    }

    [Fact]
    public async Task A_token_is_good_for_one_minute_after_its_end_and_no_longer()
    {
        JwtTokenService tokens = PlatformAdminServiceTests.Jwt();
        string justEnded = HandSignedJwt.Sign(HandSignedJwt.Payload(TimeSpan.FromSeconds(-20)));
        string late = HandSignedJwt.Sign(HandSignedJwt.Payload(TimeSpan.FromSeconds(-90)));

        (await tokens.ValidateAccessTokenAsync(justEnded)).Should().NotBeNull();
        (await tokens.ValidateAccessTokenAsync(late)).Should().BeNull();
    }

    [Fact]
    public async Task A_token_with_the_none_algorithm_is_refused()
    {
        JwtTokenService tokens = PlatformAdminServiceTests.Jwt();
        JsonObject payload = HandSignedJwt.Payload(HalfAnHour);
        string signedNone = HandSignedJwt.Sign(payload, HandSignedJwt.UnsignedHeader);

        (await tokens.ValidateAccessTokenAsync(HandSignedJwt.Sign(payload)))
            .Should()
            .NotBeNull(
                "the same payload is good with our algorithm, so only the algorithm differs"
            );
        (await tokens.ValidateAccessTokenAsync(HandSignedJwt.Unsigned(payload))).Should().BeNull();
        (await tokens.ValidateAccessTokenAsync(signedNone)).Should().BeNull();
    }

    [Fact]
    public async Task A_token_that_was_changed_after_signing_is_refused()
    {
        JwtTokenService tokens = PlatformAdminServiceTests.Jwt();
        JsonObject payload = HandSignedJwt.Payload(HalfAnHour);
        payload["role"] = "user";
        string signed = HandSignedJwt.Sign(payload);
        payload["role"] = "admin";
        string[] own = signed.Split('.');
        string[] raised = HandSignedJwt.Sign(payload).Split('.');

        (await tokens.ValidateAccessTokenAsync(signed)).Should().NotBeNull();
        (await tokens.ValidateAccessTokenAsync($"{own[0]}.{raised[1]}.{own[2]}")).Should().BeNull();
    }

    [Fact]
    public async Task A_token_of_another_issuer_audience_or_without_an_end_is_refused()
    {
        JwtTokenService tokens = PlatformAdminServiceTests.Jwt();
        JsonObject endless = HandSignedJwt.Payload(HalfAnHour);
        endless.Remove("exp");
        Dictionary<string, JsonObject> refused = new()
        {
            ["issuer"] = HandSignedJwt.Payload(HalfAnHour, issuer: "Somebody"),
            ["audience"] = HandSignedJwt.Payload(HalfAnHour, audience: "Somewhere"),
            ["no end"] = endless,
        };

        foreach ((string reason, JsonObject payload) in refused)
            (await tokens.ValidateAccessTokenAsync(HandSignedJwt.Sign(payload)))
                .Should()
                .BeNull(reason);
    }
}
