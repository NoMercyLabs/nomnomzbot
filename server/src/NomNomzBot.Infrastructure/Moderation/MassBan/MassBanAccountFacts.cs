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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;

namespace NomNomzBot.Infrastructure.Moderation.MassBan;

/// <summary>
/// What the bot already knows about the accounts of a list in one channel. Every read crosses channels by nature,
/// so the ambient tenant filter is lifted.
/// </summary>
internal static class MassBanAccountFacts
{
    /// <summary>Twitch reports a ban a moment after it was made; a later one is somebody else's.</summary>
    public static readonly TimeSpan OwnBanReportDelay = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The accounts whose restriction a moderator of this channel lifted by hand: marked on a list that is still
    /// kept, or remembered from one that is gone.
    /// </summary>
    public static async Task<HashSet<string>> LiftedByHandAsync(
        IApplicationDbContext db,
        string channelTwitchId,
        IReadOnlyCollection<string> twitchUserIds,
        CancellationToken ct
    )
    {
        HashSet<string> lifted = await db
            .MassBanBatches.AsNoTracking()
            .Where(batch => batch.ChannelTwitchId == channelTwitchId)
            .SelectMany(batch => batch.Targets)
            .Where(target =>
                target.Error == MassBanTargetMark.LiftedByHand
                && twitchUserIds.Contains(target.TwitchUserId)
            )
            .Select(target => target.TwitchUserId)
            .ToHashSetAsync(ct);
        lifted.UnionWith(
            await MassBanLiftedAccounts.FindAsync(db, channelTwitchId, twitchUserIds, ct)
        );
        return lifted;
    }

    /// <summary>The accounts that are restricted in this channel now, as far as the bot was told.</summary>
    public static async Task<HashSet<string>> RestrictedNowAsync(
        IApplicationDbContext db,
        Guid? channelId,
        IReadOnlyCollection<string> twitchUserIds,
        CancellationToken ct
    ) =>
        await db
            .ChannelLowTrustStatuses.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(flag =>
                flag.BroadcasterId == channelId
                && flag.Status == LowTrustStatuses.Restricted
                && twitchUserIds.Contains(flag.TwitchUserId)
            )
            .Select(flag => flag.TwitchUserId)
            .ToHashSetAsync(ct);

    /// <summary>When each account was last banned in this channel, by anyone, as far as the bot was told.</summary>
    public static Task<Dictionary<string, DateTime>> LastBannedAtAsync(
        IApplicationDbContext db,
        Guid? channelId,
        IReadOnlyCollection<string> twitchUserIds,
        CancellationToken ct
    ) => LastSeenAtAsync(db, ModerationHistoryEntryKinds.Ban, channelId, twitchUserIds, ct);

    /// <summary>The same for the last unban.</summary>
    public static Task<Dictionary<string, DateTime>> LastUnbannedAtAsync(
        IApplicationDbContext db,
        Guid? channelId,
        IReadOnlyCollection<string> twitchUserIds,
        CancellationToken ct
    ) => LastSeenAtAsync(db, ModerationHistoryEntryKinds.Unban, channelId, twitchUserIds, ct);

    private static async Task<Dictionary<string, DateTime>> LastSeenAtAsync(
        IApplicationDbContext db,
        string kind,
        Guid? channelId,
        IReadOnlyCollection<string> twitchUserIds,
        CancellationToken ct
    ) =>
        await db
            .ModerationHistoryEntries.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(entry =>
                entry.BroadcasterId == channelId
                && entry.Provider == AuthEnums.Platform.Twitch
                && entry.ActionType == kind
                && twitchUserIds.Contains(entry.SubjectTwitchUserId)
            )
            .GroupBy(entry => entry.SubjectTwitchUserId)
            .Select(seen => new { UserId = seen.Key, At = seen.Max(entry => entry.OccurredAt) })
            .ToDictionaryAsync(last => last.UserId, last => last.At, ct);
}
