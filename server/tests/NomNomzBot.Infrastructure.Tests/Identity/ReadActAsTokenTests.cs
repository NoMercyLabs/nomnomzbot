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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Tests.Platform.Auth;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// An act-as token that already ended is still recognized, so its refresh is answered as the operator's session.
/// Only the lifetime check is off: every other check refuses a token exactly as sign-in does.
/// </summary>
public sealed class ReadActAsTokenTests
{
    private static readonly Guid Subject = Guid.Parse("0192a000-0000-7000-8000-0000000000a1");
    private static readonly Guid Grant = Guid.Parse("0192a000-0000-7000-8000-0000000000c3");
    private static readonly TimeSpan LongEnded = TimeSpan.FromHours(-2);

    private static ImpersonationSessionService Sessions() =>
        new(
            Substitute.For<IApplicationDbContext>(),
            PlatformAdminServiceTests.Jwt(),
            Substitute.For<ISessionRevocationService>(),
            Substitute.For<ITenantMemberDirectoryService>(),
            TimeProvider.System
        );

    private static JsonObject ActAs(JsonObject payload)
    {
        payload[ClaimTypes.NameIdentifier] = Subject.ToString();
        payload["sid"] = Grant.ToString();
        payload["act"] = "operator-id";
        return payload;
    }

    [Fact]
    public async Task An_ended_act_as_token_names_its_subject_grant_and_operator()
    {
        string token = HandSignedJwt.Sign(ActAs(HandSignedJwt.Payload(LongEnded)));

        ActAsTokenClaims? claims = await Sessions().ReadActAsTokenAsync(token);

        claims.Should().Be(new ActAsTokenClaims(Subject, Grant, "operator-id"));
    }

    [Fact]
    public async Task A_token_with_no_operator_is_not_an_act_as_token()
    {
        JsonObject payload = ActAs(HandSignedJwt.Payload(LongEnded));
        payload.Remove("act");

        (await Sessions().ReadActAsTokenAsync(HandSignedJwt.Sign(payload))).Should().BeNull();
    }

    [Fact]
    public async Task A_wrong_issuer_audience_key_or_signature_is_refused()
    {
        ImpersonationSessionService sessions = Sessions();
        JsonObject good = ActAs(HandSignedJwt.Payload(LongEnded));
        Dictionary<string, string> refused = new()
        {
            ["issuer"] = HandSignedJwt.Sign(
                ActAs(HandSignedJwt.Payload(LongEnded, issuer: "Somebody"))
            ),
            ["audience"] = HandSignedJwt.Sign(
                ActAs(HandSignedJwt.Payload(LongEnded, audience: "Somewhere"))
            ),
            ["key"] = HandSignedJwt.Sign(
                good,
                secret: "different-key-that-is-at-least-32-bytes-long-x!"
            ),
            ["no signature"] = HandSignedJwt.Unsigned(good),
            ["empty"] = string.Empty,
        };

        foreach ((string reason, string token) in refused)
            (await sessions.ReadActAsTokenAsync(token)).Should().BeNull(reason);
    }
}
