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

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Moderation.Entities;
using RecordEntity = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// Finds the legs of network nukes. A nuke keeps them in the channel where it started, so every read crosses
/// channels: the tenant filter is lifted and the soft delete re-applied.
/// </summary>
internal static class NetworkNukeLegs
{
    /// <summary>The text only a restrict leg holds.</summary>
    public const string RestrictMark = $"\"Action\":\"{NetworkNukeService.RestrictAction}\"";

    private const string BanMark = $"\"Action\":\"{NetworkNukeService.BanAction}\"";

    /// <summary>
    /// The legs that did this <see cref="MassBanAction"/> to one of these accounts in this channel, of every nuke
    /// that is still kept.
    /// </summary>
    public static async Task<List<NetworkNukeLeg>> FindAsync(
        IApplicationDbContext db,
        string channelTwitchId,
        string action,
        IReadOnlyCollection<string> twitchUserIds,
        CancellationToken ct
    )
    {
        bool bans = action == MassBanAction.Ban;
        List<NetworkNukeBatch> nukes = await db
            .NetworkNukeBatches.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(nuke =>
                nuke.DeletedAt == null
                && nuke.TargetTwitchUserId != null
                && twitchUserIds.Contains(nuke.TargetTwitchUserId)
            )
            .Where(nuke =>
                !bans
                || db.Channels.Any(channel =>
                    channel.Id == nuke.OriginBroadcasterId
                    && channel.TwitchChannelId == channelTwitchId
                )
            )
            .ToListAsync(ct);
        if (nukes.Count == 0)
            return [];

        List<Guid> origins = [.. nukes.Select(nuke => nuke.OriginBroadcasterId).Distinct()];
        string mark = bans ? BanMark : RestrictMark;
        List<RecordEntity> records = await db
            .Records.IgnoreQueryFilters()
            .Where(record =>
                origins.Contains(record.BroadcasterId)
                && record.RecordType == ModerationActionRecord.RecordType
                && record.DeletedAt == null
                && record.Data.Contains(mark)
            )
            .ToListAsync(ct);
        return
        [
            .. Join(nukes, records)
                .Where(leg => bans || leg.Data.ChannelTwitchId == channelTwitchId),
        ];
    }

    /// <summary>Every leg of one nuke.</summary>
    public static async Task<List<NetworkNukeLeg>> OfNukeAsync(
        IApplicationDbContext db,
        NetworkNukeBatch nuke,
        CancellationToken ct
    )
    {
        string nukeMark = nuke.Id.ToString();
        List<RecordEntity> records = await db
            .Records.IgnoreQueryFilters()
            .Where(record =>
                record.RecordType == ModerationActionRecord.RecordType
                && record.DeletedAt == null
                && record.Data.Contains(nukeMark)
            )
            .ToListAsync(ct);
        return Join([nuke], records);
    }

    /// <summary>The Twitch channel a leg acted in. Only a ban leg does not name it: that is where the nuke started.</summary>
    public static async Task<string?> ChannelTwitchIdAsync(
        IApplicationDbContext db,
        NetworkNukeLeg leg,
        CancellationToken ct
    )
    {
        if (leg.Data.ChannelTwitchId is not null || leg.Action == MassBanAction.Restrict)
            return leg.Data.ChannelTwitchId;
        return await db
            .Channels.IgnoreQueryFilters()
            .Where(channel => channel.Id == leg.Nuke.OriginBroadcasterId)
            .Select(channel => channel.TwitchChannelId)
            .FirstOrDefaultAsync(ct);
    }

    private static List<NetworkNukeLeg> Join(
        List<NetworkNukeBatch> nukes,
        List<RecordEntity> records
    )
    {
        Dictionary<Guid, NetworkNukeBatch> byId = nukes.ToDictionary(nuke => nuke.Id);
        List<NetworkNukeLeg> legs = [];
        foreach (RecordEntity record in records)
            if (
                JsonSerializer.Deserialize<NetworkNukeService.NukeActionData>(record.Data)
                    is { NetworkNukeBatchId: { } nukeId } data
                && byId.TryGetValue(nukeId, out NetworkNukeBatch? nuke)
            )
                legs.Add(new(nuke, record, data));
        return legs;
    }
}
