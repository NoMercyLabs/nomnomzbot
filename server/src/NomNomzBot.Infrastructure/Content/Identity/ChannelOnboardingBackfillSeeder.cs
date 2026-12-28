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

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Content;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Content.Identity;

/// <summary>
/// Repairs channels left behind before every owner sign-in went through <see cref="ChannelOnboardingWriter"/>:
/// <list type="number">
/// <item>A moderator-mode tenant whose owner DID sign in later stayed un-onboarded, so the bot never served
/// it. It is promoted only when the owner's own Twitch grant is vaulted on that tenant — a live
/// <c>twitch</c> <see cref="Domain.Integrations.Entities.IntegrationConnection"/> whose account is the
/// broadcaster. Only the owner's sign-in writes that row, so a tenant only a moderator ever opened stays
/// un-onboarded (opt-in).</item>
/// <item>Every <see cref="PlatformConnection"/> gets in step with its channel: the previous version, which runs
/// beside this one during a release, writes only the channel or an incomplete connection.</item>
/// </list>
/// Idempotent: a promoted channel is onboarded and a connection in step does not change, so a re-run saves nothing.
/// The seed handlers of a promoted channel run from <c>OnboardedChannelSeedBackfillService</c> at startup.
/// </summary>
public sealed class ChannelOnboardingBackfillSeeder : ISeeder
{
    private const int OwnersPerRead = 500;

    private readonly IApplicationDbContext _db;
    private readonly TimeProvider _clock;
    private readonly ILogger<ChannelOnboardingBackfillSeeder> _logger;

    public ChannelOnboardingBackfillSeeder(
        IApplicationDbContext db,
        TimeProvider clock,
        ILogger<ChannelOnboardingBackfillSeeder> logger
    )
    {
        _db = db;
        _clock = clock;
        _logger = logger;
    }

    public int Order => 930;

    public async Task SeedAsync(CancellationToken ct = default)
    {
        List<Channel> promoted = await PromoteOwnerSignedInTenantsAsync(ct);
        int backfilled = await RepairPlatformConnectionsAsync(ct);

        foreach (Channel channel in promoted)
            _logger.LogWarning(
                "Onboarded channel {ChannelId} ({Name}): its owner had signed in but the tenant was left un-onboarded",
                channel.Id,
                channel.Name
            );

        if (backfilled > 0)
            _logger.LogInformation(
                "Added the missing platform connection of {Count} channel(s)",
                backfilled
            );
    }

    private async Task<List<Channel>> PromoteOwnerSignedInTenantsAsync(CancellationToken ct)
    {
        List<Channel> candidates = await _db
            .Channels.IgnoreQueryFilters()
            .Where(c => c.DeletedAt == null && !c.IsOnboarded && c.TwitchChannelId != null)
            .ToListAsync(ct);
        if (candidates.Count == 0)
            return [];

        List<Guid?> candidateIds = [.. candidates.Select(c => (Guid?)c.Id)];
        List<(Guid? BroadcasterId, string? AccountId)> ownerGrants = await _db
            .IntegrationConnections.IgnoreQueryFilters()
            .Where(i =>
                candidateIds.Contains(i.BroadcasterId)
                && i.Provider == AuthEnums.IntegrationProvider.Twitch
                && i.DeletedAt == null
            )
            .Select(i => new ValueTuple<Guid?, string?>(i.BroadcasterId, i.ProviderAccountId))
            .ToListAsync(ct);
        HashSet<(Guid?, string?)> signedIn = [.. ownerGrants];

        List<Channel> promoted =
        [
            .. candidates.Where(c => signedIn.Contains((c.Id, c.TwitchChannelId))),
        ];
        if (promoted.Count == 0)
            return [];

        Dictionary<Guid, string> ownerNames = await OwnerDisplayNamesAsync(promoted, ct);
        DateTime now = _clock.GetUtcNow().UtcDateTime;
        foreach (Channel channel in promoted)
            await ChannelOnboardingWriter.OnboardAsync(
                _db,
                channel,
                ownerNames.GetValueOrDefault(channel.OwnerUserId, channel.Name),
                now,
                ct
            );

        return promoted;
    }

    private async Task<int> RepairPlatformConnectionsAsync(CancellationToken ct)
    {
        List<Channel> missing = await _db
            .Channels.IgnoreQueryFilters()
            .Where(c =>
                !_db.PlatformConnections.Any(p =>
                    p.Provider == c.Provider && p.ExternalChannelId == c.ExternalChannelId
                )
            )
            .ToListAsync(ct);
        DateTime now = _clock.GetUtcNow().UtcDateTime;
        List<Guid> owners = await _db
            .Channels.IgnoreQueryFilters()
            .Select(c => c.OwnerUserId)
            .Distinct()
            .ToListAsync(ct);
        foreach (Guid[] some in owners.Chunk(OwnersPerRead))
            await ChannelConnectionWriter.SyncAsync((DbContext)_db, some, now, ct);

        // The owner's name is their Twitch name; on another platform the channel's own name is closer.
        List<Channel> onTwitch = [.. missing.Where(c => c.Provider == AuthEnums.Platform.Twitch)];
        Dictionary<Guid, string> ownerNames = await OwnerDisplayNamesAsync(onTwitch, ct);
        foreach (Channel channel in onTwitch)
            await ChannelConnectionWriter.SetDisplayNameAsync(
                _db,
                channel,
                ownerNames.GetValueOrDefault(channel.OwnerUserId, channel.Name),
                now,
                ct
            );

        return missing.Count;
    }

    private Task<Dictionary<Guid, string>> OwnerDisplayNamesAsync(
        List<Channel> channels,
        CancellationToken ct
    )
    {
        List<Guid> ownerIds = [.. channels.Select(c => c.OwnerUserId)];
        return _db
            .Users.IgnoreQueryFilters()
            .Where(u => ownerIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);
    }
}
