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
using NomNomzBot.Domain.Platform.Entities;

namespace NomNomzBot.Infrastructure.Moderation.MassBan;

/// <summary>
/// The accounts a moderator freed by hand, one <see cref="Record"/> per account in the channel's own log. It
/// outlives the shared ban list that restricted them, and holds nothing but the account's id. The
/// <c>UserId</c> is the freed person, so their export and their erasure cover it.
/// </summary>
internal static class MassBanLiftedAccounts
{
    public const string RecordType = "mass_ban_lifted";
    private const string NoData = "{}";

    /// <summary>
    /// Adds the accounts that are not remembered yet. The caller saves, so the memory and the change that needs it
    /// succeed or fail together.
    /// </summary>
    public static async Task RememberAsync(
        IApplicationDbContext db,
        Guid channelId,
        IReadOnlyCollection<string> twitchUserIds,
        CancellationToken ct
    )
    {
        if (twitchUserIds.Count == 0)
            return;

        HashSet<string> known = await Remembered(db, twitchUserIds)
            .Where(record => record.BroadcasterId == channelId)
            .Select(record => record.UserId)
            .ToHashSetAsync(ct);
        db.Records.AddRange(
            twitchUserIds
                .Distinct()
                .Where(userId => !known.Contains(userId))
                .Select(userId => new Record
                {
                    BroadcasterId = channelId,
                    RecordType = RecordType,
                    UserId = userId,
                    Data = NoData,
                })
        );
    }

    /// <summary>Which of these accounts a moderator of this channel freed by hand.</summary>
    public static async Task<HashSet<string>> FindAsync(
        IApplicationDbContext db,
        string channelTwitchId,
        IReadOnlyCollection<string> twitchUserIds,
        CancellationToken ct
    ) =>
        await Remembered(db, twitchUserIds)
            .Where(record =>
                db.Channels.Any(channel =>
                    channel.Id == record.BroadcasterId && channel.TwitchChannelId == channelTwitchId
                )
            )
            .Select(record => record.UserId)
            .ToHashSetAsync(ct);

    // The lists run without an ambient channel, so the tenant filter is lifted and the soft delete re-applied.
    private static IQueryable<Record> Remembered(
        IApplicationDbContext db,
        IReadOnlyCollection<string> twitchUserIds
    ) =>
        db
            .Records.IgnoreQueryFilters()
            .Where(record =>
                record.RecordType == RecordType
                && record.DeletedAt == null
                && twitchUserIds.Contains(record.UserId)
            );
}
