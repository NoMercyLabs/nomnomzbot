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
using NomNomzBot.Domain.Moderation.Entities;

namespace NomNomzBot.Infrastructure.Moderation.MassBan;

/// <summary>
/// Deletes the shared ban lists (<see cref="MassBanBatch"/>) and the network nukes that ended long ago. The bans
/// and restrictions on Twitch stay. Who a moderator freed by hand moves to <see cref="MassBanLiftedAccounts"/>, so
/// a later list still leaves them alone.
/// </summary>
internal static class SharedBanListRetention
{
    private const string RestrictLegMark = $"\"Action\":\"{NetworkNukeService.RestrictAction}\"";

    /// <summary>Deletes what ended at or before <paramref name="endedBefore"/>; returns how many lists went.</summary>
    public static async Task<int> TrimAsync(
        IApplicationDbContext db,
        DateTime endedBefore,
        CancellationToken ct
    ) => await TrimListsAsync(db, endedBefore, ct) + await TrimNukesAsync(db, endedBefore, ct);

    private static async Task<int> TrimListsAsync(
        IApplicationDbContext db,
        DateTime endedBefore,
        CancellationToken ct
    )
    {
        List<Guid> ended = await Ended(db.MassBanBatches, endedBefore)
            .OrderBy(batch => batch.RequestedAt)
            .Select(batch => batch.Id)
            .ToListAsync(ct);
        foreach (Guid batchId in ended)
        {
            MassBanBatch batch = await db
                .MassBanBatches.Include(row => row.Targets)
                .SingleAsync(row => row.Id == batchId, ct);
            await KeepMemoryAsync(db, batch, ct);
            db.MassBanBatches.Remove(batch);
            await db.SaveChangesAsync(ct);
        }
        return ended.Count;
    }

    // A list without an end still waits for the stream or is at work. One that is being taken back is not done either.
    private static IQueryable<MassBanBatch> Ended(
        IQueryable<MassBanBatch> batches,
        DateTime endedBefore
    ) =>
        batches
            .Where(batch =>
                (batch.CompletedAt ?? batch.DeclinedAt ?? batch.RequestedAt) <= endedBefore
            )
            .Where(batch =>
                batch.CompletedAt != null
                || batch.DeclinedAt != null
                || batch.Targets.All(target => target.ProcessedAt != null)
            )
            .Where(batch =>
                !batch.Targets.Any(target => target.Banned && target.NextAttemptAt != null)
            );

    private static async Task KeepMemoryAsync(
        IApplicationDbContext db,
        MassBanBatch batch,
        CancellationToken ct
    )
    {
        Guid? channelId = await db
            .Channels.IgnoreQueryFilters()
            .Where(channel => channel.TwitchChannelId == batch.ChannelTwitchId)
            .Select(channel => (Guid?)channel.Id)
            .FirstOrDefaultAsync(ct);
        // The bot hears of a lift only in a channel it knows, so elsewhere there is nothing to remember.
        if (channelId is not { } knownChannelId)
            return;

        await MassBanLiftedAccounts.RememberAsync(
            db,
            knownChannelId,
            [
                .. batch
                    .Targets.Where(target => target.Error == MassBanTargetMark.LiftedByHand)
                    .Select(target => target.TwitchUserId),
            ],
            ct
        );
        if (batch.Action == MassBanAction.Restrict)
            await MarkStandingRestrictionsAsync(db, batch, knownChannelId, ct);
    }

    // The restriction outlives its list, so the flag itself has to say where it came from. Another list that holds
    // the account still sees a lift; its own end sets the mark.
    private static async Task MarkStandingRestrictionsAsync(
        IApplicationDbContext db,
        MassBanBatch batch,
        Guid channelId,
        CancellationToken ct
    )
    {
        List<string> held =
        [
            .. batch.Targets.Where(target => target.Banned).Select(target => target.TwitchUserId),
        ];
        List<string> heldElsewhere = await db
            .MassBanBatches.Where(other =>
                other.Id != batch.Id
                && other.ChannelTwitchId == batch.ChannelTwitchId
                && other.Action == MassBanAction.Restrict
            )
            .SelectMany(other => other.Targets)
            .Where(target => target.Banned && held.Contains(target.TwitchUserId))
            .Select(target => target.TwitchUserId)
            .ToListAsync(ct);
        List<string> last = [.. held.Except(heldElsewhere)];
        List<ChannelLowTrustStatus> standing = await db
            .ChannelLowTrustStatuses.IgnoreQueryFilters()
            .Where(flag =>
                flag.BroadcasterId == channelId
                && flag.Status == LowTrustStatuses.Restricted
                && last.Contains(flag.TwitchUserId)
            )
            .ToListAsync(ct);
        foreach (ChannelLowTrustStatus flag in standing)
            flag.PlacedBySharedList = true;
    }

    private static async Task<int> TrimNukesAsync(
        IApplicationDbContext db,
        DateTime endedBefore,
        CancellationToken ct
    )
    {
        List<Guid> ended = await db
            .NetworkNukeBatches.IgnoreQueryFilters()
            .Where(batch => batch.CreatedAt <= endedBefore)
            .Select(batch => batch.Id)
            .ToListAsync(ct);
        foreach (Guid batchId in ended)
        {
            // The legs go first: a pass that stops halfway finds the batch again. The ban in the origin channel
            // stays in that channel's own log.
            string batchMark = batchId.ToString();
            await db
                .Records.IgnoreQueryFilters()
                .Where(record =>
                    record.RecordType == ModerationActionRecord.RecordType
                    && record.Data.Contains(batchMark)
                    && record.Data.Contains(RestrictLegMark)
                )
                .ExecuteDeleteAsync(ct);
            await db
                .NetworkNukeBatches.IgnoreQueryFilters()
                .Where(batch => batch.Id == batchId)
                .ExecuteDeleteAsync(ct);
        }
        return ended.Count;
    }
}
