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

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Automation.Entities;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Infrastructure.AutomationApi;

namespace NomNomzBot.Infrastructure.Tests.AutomationApi;

/// <summary>
/// Proves the data-plane credential check (automation-api.md §3): a valid secret resolves to the
/// principal with the token's channel, scopes, and allowlist, and stamps <c>LastUsedAt</c>; an
/// unknown, expired, revoked, or soft-deleted secret is rejected with ONE uniform failure that never
/// says why; the <c>LastUsedAt</c> stamp is throttled so rapid calls don't write on every request.
/// </summary>
public sealed class AutomationTokenAuthenticatorTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000f101");
    private static readonly DateTime T0 = new(2026, 7, 17, 10, 0, 0, DateTimeKind.Utc);
    private const string Secret = "nnzb_ak_deadbeef";

    private static (
        AutomationTokenAuthenticator Sut,
        AutomationTestDbContext Db,
        FakeTimeProvider Clock
    ) Build()
    {
        AutomationTestDbContext db = AutomationTestDbContext.New();
        FakeTimeProvider clock = new(new(T0));
        return (new(db, clock), db, clock);
    }

    private static AutomationApiToken Seed(
        AutomationTestDbContext db,
        DateTime? expiresAt = null,
        DateTime? revokedAt = null,
        DateTime? deletedAt = null
    )
    {
        AutomationApiToken token = new()
        {
            BroadcasterId = Channel,
            Name = "deck",
            TokenHash = AutomationApiTokenService.HashSecret(Secret),
            TokenPrefix = Secret[..12],
            ScopesJson = """["invoke","events"]""",
            AllowedPipelineIdsJson = null,
            ExpiresAt = expiresAt,
            RevokedAt = revokedAt,
            DeletedAt = deletedAt,
            CreatedByUserId = Guid.NewGuid(),
        };
        db.AutomationApiTokens.Add(token);
        db.SaveChanges();
        return token;
    }

    [Fact]
    public async Task A_valid_secret_resolves_the_principal_and_stamps_LastUsedAt()
    {
        (AutomationTokenAuthenticator sut, AutomationTestDbContext db, _) = Build();
        AutomationApiToken token = Seed(db);

        Result<AutomationPrincipal> result = await sut.AuthenticateAsync(Secret);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.BroadcasterId.Should().Be(Channel);
        result.Value.TokenId.Should().Be(token.Id);
        result.Value.TokenName.Should().Be("deck");
        result.Value.Scopes.Should().BeEquivalentTo(["invoke", "events"]);
        result.Value.AllowedTargets.Should().BeNull();
        (await db.AutomationApiTokens.SingleAsync()).LastUsedAt.Should().Be(T0);
    }

    [Fact]
    public async Task A_token_issued_with_the_old_pipeline_list_resolves_to_pipeline_targets()
    {
        (AutomationTokenAuthenticator sut, AutomationTestDbContext db, _) = Build();
        AutomationApiToken token = Seed(db);
        Guid pipelineId = Guid.NewGuid();
        token.AllowedPipelineIdsJson = $"[\"{pipelineId}\"]";
        db.SaveChanges();

        Result<AutomationPrincipal> result = await sut.AuthenticateAsync(Secret);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result
            .Value.AllowedTargets.Should()
            .Equal(new BindingTarget(BindingTargetKind.Pipeline, pipelineId.ToString()));
        result
            .Value.Allows(new(BindingTargetKind.Pipeline, pipelineId.ToString()))
            .Should()
            .BeTrue();
        result
            .Value.Allows(new(BindingTargetKind.Command, pipelineId.ToString()))
            .Should()
            .BeFalse();
    }

    [Fact]
    public async Task A_token_with_the_new_target_list_resolves_every_kind()
    {
        (AutomationTokenAuthenticator sut, AutomationTestDbContext db, _) = Build();
        AutomationApiToken token = Seed(db);
        BindingTarget[] pinned =
        [
            new(BindingTargetKind.Command, "hug"),
            new(BindingTargetKind.Action, ActionType: "send_message"),
        ];
        token.AllowedTargetsJson = BindingTargetJson.SerializeList(pinned);
        db.SaveChanges();

        Result<AutomationPrincipal> result = await sut.AuthenticateAsync(Secret);

        result.Value.AllowedTargets.Should().BeEquivalentTo(pinned);
    }

    [Theory]
    [InlineData(null, null, true)]
    [InlineData("""["send_message"]""", """["send_message"]""", true)]
    [InlineData("""["send_message"]""", """["send_message","music_play"]""", false)]
    [InlineData("""["send_message"]""", "[]", false)]
    [InlineData(null, """["send_message"]""", false)]
    public async Task An_open_sign_in_ends_when_the_picked_steps_of_its_key_change(
        string? stepsAtSignIn,
        string? stepsNow,
        bool staysValid
    )
    {
        (AutomationTokenAuthenticator authenticator, AutomationTestDbContext db, _) = Build();
        AutomationApiToken token = Seed(db);
        token.AllowedStepsJson = stepsAtSignIn;
        await db.SaveChangesAsync();
        Result<AutomationPrincipal> signedIn = await authenticator.AuthenticateAsync(Secret);
        token.AllowedStepsJson = stepsNow;
        await db.SaveChangesAsync();

        bool isValid = await authenticator.IsStillValidAsync(signedIn.Value);

        isValid.Should().Be(staysValid);
    }

    [Fact]
    public async Task The_LastUsedAt_stamp_is_throttled_to_one_write_per_minute()
    {
        (AutomationTokenAuthenticator sut, AutomationTestDbContext db, FakeTimeProvider clock) =
            Build();
        Seed(db);

        await sut.AuthenticateAsync(Secret); // stamps T0
        clock.Advance(TimeSpan.FromSeconds(30));
        await sut.AuthenticateAsync(Secret); // inside the window — no new write
        (await db.AutomationApiTokens.SingleAsync()).LastUsedAt.Should().Be(T0);

        clock.Advance(TimeSpan.FromSeconds(31));
        await sut.AuthenticateAsync(Secret); // window elapsed — stamps again
        (await db.AutomationApiTokens.SingleAsync()).LastUsedAt.Should().Be(T0.AddSeconds(61));
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("revoked")]
    [InlineData("deleted")]
    [InlineData("unknown")]
    public async Task A_dead_or_unknown_secret_is_rejected_uniformly(string kind)
    {
        (AutomationTokenAuthenticator sut, AutomationTestDbContext db, _) = Build();
        switch (kind)
        {
            case "expired":
                Seed(db, expiresAt: T0.AddMinutes(-1));
                break;
            case "revoked":
                Seed(db, revokedAt: T0.AddMinutes(-1));
                break;
            case "deleted":
                Seed(db, deletedAt: T0.AddMinutes(-1));
                break;
            case "unknown":
                break; // nothing seeded
        }

        Result<AutomationPrincipal> result = await sut.AuthenticateAsync(Secret);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("UNAUTHENTICATED");
        result
            .ErrorMessage.Should()
            .Be("Invalid automation token.", "the reason a credential failed is never disclosed");
    }
}
