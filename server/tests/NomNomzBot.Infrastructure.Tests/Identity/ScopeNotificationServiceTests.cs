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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.DTOs.Twitch;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Proves the general missing-scope mechanism (identity-auth §3.4a): the missing-scope set is computed from
/// granted-vs-required (the offered-feature → scope registry), a runtime <c>missing_scope</c> failure records a
/// gap exactly once, a re-grant clears the gap, and the re-grant scope set is the union (granted ∪ missing) so
/// the existing grant is never dropped.
/// </summary>
public sealed class ScopeNotificationServiceTests
{
    private static readonly Guid Tenant = Guid.Parse("0192a000-0000-7000-8000-0000000000f1");

    private static (ScopeNotificationService Service, AuthDbContext Db) Build()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        ScopeNotificationService service = new(
            db,
            new(),
            TimeProvider.System,
            NullLogger<ScopeNotificationService>.Instance
        );
        return (service, db);
    }

    private static async Task SeedTwitchConnectionAsync(AuthDbContext db, params string[] scopes)
    {
        db.IntegrationConnections.Add(
            new()
            {
                BroadcasterId = Tenant,
                Provider = AuthEnums.IntegrationProvider.Twitch,
                Status = AuthEnums.IntegrationStatus.Connected,
                Scopes = [.. scopes],
            }
        );
        await db.SaveChangesAsync();
    }

    // ─── granted-vs-required computation ────────────────────────────────────────

    [Fact]
    public async Task GetMissingScopes_ReportsEveryOfferedScopeTheConnectionLacks_GroupedByFeature()
    {
        (ScopeNotificationService service, AuthDbContext db) = Build();
        // Holds the followers scope only — every other offered feature's scope is missing.
        await SeedTwitchConnectionAsync(db, "moderator:read:followers");

        Result<MissingScopesDto> result = await service.GetMissingScopesAsync(Tenant);

        result.IsSuccess.Should().BeTrue();
        IReadOnlyList<string> missing = [.. result.Value.Scopes.Select(s => s.Scope)];

        // The granted scope is NOT listed; representative missing ones ARE.
        missing.Should().NotContain("moderator:read:followers");
        missing.Should().Contain("channel:read:subscriptions");
        missing.Should().Contain("channel:read:polls");

        // A scope that gates a feature carries that feature attribution.
        MissingScopeDto subs = result.Value.Scopes.Single(s =>
            s.Scope == "channel:read:subscriptions"
        );
        subs.Features.Should().Contain("subscriptions");
        // Purely proactive (the connection never held it) — not detected from a runtime failure.
        subs.DetectedAtRuntime.Should().BeFalse();
    }

    [Fact]
    public async Task GetMissingScopes_ModeratedChannelsGap_CarriesItsOwnFeatureAttribution()
    {
        // aa506ff1 trimmed the login base to 3 scopes, so `user:read:moderated_channels` (needed by "channels I
        // moderate", GET /helix/moderation/channels) is now unheld on every fresh login. It must surface here
        // with its own named feature — not as a bare, undescribed scope string in the banner.
        (ScopeNotificationService service, AuthDbContext db) = Build();
        await SeedTwitchConnectionAsync(db, "user:read:chat", "user:write:chat", "user:read:email");

        Result<MissingScopesDto> result = await service.GetMissingScopesAsync(Tenant);

        MissingScopeDto moderated = result.Value.Scopes.Single(s =>
            s.Scope == "user:read:moderated_channels"
        );
        moderated.Features.Should().Contain("moderated_channels");
    }

    [Fact]
    public async Task GetMissingScopes_WhenAllOfferedScopesGranted_IsEmpty()
    {
        (ScopeNotificationService service, AuthDbContext db) = Build();
        // Every scope every offered feature needs, PLUS every scope any Helix sub-client method actually
        // declares (TwitchScopeRegistry) — derived from both sources themselves so this test can never drift
        // behind a new FeatureScopeMap entry or a new [RequiresTwitchScope] method.
        string[] all =
        [
            .. FeatureScopeMap
                .Features.Values.SelectMany(scopes => scopes)
                .Concat(new TwitchScopeRegistry().FullCatalogue)
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
        await SeedTwitchConnectionAsync(db, all);

        Result<MissingScopesDto> result = await service.GetMissingScopesAsync(Tenant);

        result.Value.Scopes.Should().BeEmpty();
    }

    [Fact]
    public async Task GetMissingScopes_WhenNoTwitchConnection_IsNotFound()
    {
        (ScopeNotificationService service, _) = Build();

        Result<MissingScopesDto> result = await service.GetMissingScopesAsync(Tenant);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
    }

    // ─── reactive detection + idempotency ───────────────────────────────────────

    [Fact]
    public async Task RecordMissingScope_FirstTimeRecordsAGap_ThenIsIdempotent()
    {
        (ScopeNotificationService service, AuthDbContext db) = Build();
        await SeedTwitchConnectionAsync(db, "moderator:read:followers");

        Result<bool> first = await service.RecordMissingScopeAsync(
            Tenant,
            "channel:read:subscriptions",
            "subscriptions"
        );
        Result<bool> second = await service.RecordMissingScopeAsync(
            Tenant,
            "channel:read:subscriptions",
            "subscriptions"
        );

        first.Value.Should().BeTrue("the first detection records a new gap");
        second.Value.Should().BeFalse("a re-detection of the same gap is a no-op");

        // Exactly one row — never duplicated.
        List<ChannelMissingScope> rows = await db
            .ChannelMissingScopes.Where(m => m.BroadcasterId == Tenant)
            .ToListAsync();
        rows.Should().ContainSingle();
        rows[0].Scope.Should().Be("channel:read:subscriptions");
        rows[0].Feature.Should().Be("subscriptions");
    }

    [Fact]
    public async Task RecordMissingScope_ForAScopeTheConnectionActuallyHolds_IsANoOp()
    {
        (ScopeNotificationService service, AuthDbContext db) = Build();
        await SeedTwitchConnectionAsync(db, "channel:read:subscriptions");

        // A stale failure for a scope that is in fact granted must not get stuck as a gap.
        Result<bool> recorded = await service.RecordMissingScopeAsync(
            Tenant,
            "channel:read:subscriptions",
            "subscriptions"
        );

        recorded.Value.Should().BeFalse();
        (await db.ChannelMissingScopes.AnyAsync()).Should().BeFalse();
    }

    // ─── re-grant clears the gap + union scope set ──────────────────────────────

    [Fact]
    public async Task ClearResolved_RemovesGapsTheNewGrantSatisfies()
    {
        (ScopeNotificationService service, AuthDbContext db) = Build();
        await SeedTwitchConnectionAsync(db, "moderator:read:followers");
        await service.RecordMissingScopeAsync(
            Tenant,
            "channel:read:subscriptions",
            "subscriptions"
        );
        await service.RecordMissingScopeAsync(Tenant, "bits:read", "bits");

        // A re-grant now holds the subscriptions scope (but not bits) — only that gap clears.
        Result<IReadOnlyList<string>> cleared = await service.ClearResolvedAsync(
            Tenant,
            ["moderator:read:followers", "channel:read:subscriptions"]
        );

        cleared.Value.Should().ContainSingle().Which.Should().Be("channel:read:subscriptions");
        List<string> remaining =
        [
            .. (await db.ChannelMissingScopes.ToListAsync()).Select(m => m.Scope),
        ];
        remaining.Should().ContainSingle().Which.Should().Be("bits:read");
    }

    [Fact]
    public async Task BuildRegrantScopeSet_IsTheUnionOfGrantedAndMissing_NeverDroppingExisting()
    {
        (ScopeNotificationService service, AuthDbContext db) = Build();
        // Already holds two scopes; everything else an offered feature needs is missing.
        await SeedTwitchConnectionAsync(db, "moderator:read:followers", "bits:read");

        Result<IReadOnlyList<string>> regrant = await service.BuildRegrantScopeSetAsync(Tenant);

        regrant.IsSuccess.Should().BeTrue();
        // The union KEEPS the already-granted scopes …
        regrant.Value.Should().Contain("moderator:read:followers");
        regrant.Value.Should().Contain("bits:read");
        // … AND adds the missing ones.
        regrant.Value.Should().Contain("channel:read:subscriptions");
        regrant.Value.Should().Contain("channel:manage:polls");
        // No duplicates.
        regrant.Value.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task BuildRegrantScopeSet_WhenNothingMissing_AsksForTheSameSetAgain()
    {
        (ScopeNotificationService service, AuthDbContext db) = Build();
        // The full offered-feature + registry scope set, derived from both so this can never drift behind them.
        string[] all =
        [
            .. FeatureScopeMap
                .Features.Values.SelectMany(scopes => scopes)
                .Concat(new TwitchScopeRegistry().FullCatalogue)
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
        await SeedTwitchConnectionAsync(db, all);

        Result<IReadOnlyList<string>> regrant = await service.BuildRegrantScopeSetAsync(Tenant);

        regrant.Value.Should().BeEquivalentTo(all);
    }
}

/// <summary>Records every chat message sent, so a test can assert that none was.</summary>
internal sealed class SpyChatProvider : IChatProvider
{
    public List<(Guid BroadcasterId, string Message)> Sent { get; } = [];

    public Task<bool> SendMessageAsync(
        Guid broadcasterId,
        string message,
        CancellationToken cancellationToken = default
    )
    {
        Sent.Add((broadcasterId, message));
        return Task.FromResult(true);
    }

    public Task<bool> SendMessageAsBroadcasterAsync(
        Guid broadcasterId,
        string message,
        CancellationToken cancellationToken = default
    )
    {
        Sent.Add((broadcasterId, message));
        return Task.FromResult(true);
    }

    public Task<bool> SendReplyAsync(
        Guid broadcasterId,
        string replyToMessageId,
        string message,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(true);

    public Task<bool> TimeoutUserAsync(
        Guid broadcasterId,
        string userId,
        int durationSeconds,
        string? reason = null,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(true);

    public Task<bool> BanUserAsync(
        Guid broadcasterId,
        string userId,
        string? reason = null,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(true);

    public Task<ChatUnbanOutcome> UnbanUserAsync(
        Guid broadcasterId,
        string userId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(ChatUnbanOutcome.Success);

    public Task<bool> DeleteMessageAsync(
        Guid broadcasterId,
        string messageId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(true);
}
