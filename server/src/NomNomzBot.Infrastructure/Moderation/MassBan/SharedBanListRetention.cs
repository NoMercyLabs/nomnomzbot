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
using NomNomzBot.Domain.Platform.Entities;

namespace NomNomzBot.Infrastructure.Moderation.MassBan;

/// <summary>
/// Deletes the shared ban lists (<see cref="MassBanBatch"/>) and the network nukes that ended long ago. The bans
/// and restrictions on Twitch stay. Who a moderator freed by hand moves to <see cref="MassBanLiftedAccounts"/>, so
/// a later list still leaves them alone.
/// </summary>
internal static class SharedBanListRetention
{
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

    // A list without an end counts from its request: one that waited this long for a stream or an answer must not act
    // on people any more. One that is being taken back stays until that is done.
    private static IQueryable<MassBanBatch> Ended(
        IQueryable<MassBanBatch> batches,
        DateTime endedBefore
    ) =>
        batches
            .Where(batch =>
                (batch.CompletedAt ?? batch.DeclinedAt ?? batch.RequestedAt) <= endedBefore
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
        // The bot hears of a lift only in a channel it knows, so elsewhere there is nothing to remember.
        if (await FindChannelAsync(db, batch.ChannelTwitchId, ct) is { } knownChannelId)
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
        EndedRequest ended = new(
            batch.Id,
            batch.ChannelTwitchId,
            batch.Action,
            batch.RequestedAt,
            Placed: batch
                .Targets.Where(target =>
                    target.Banned && target.Error != MassBanTargetMark.HeldBefore
                )
                .ToDictionary(
                    target => target.TwitchUserId,
                    target => target.ProcessedAt ?? batch.RequestedAt
                )
        );
        await PassOnAsync(db, ended, ct);
    }

    // Another request takes over in every channel, also one the bot does not know. Only a known channel has a flag.
    private static async Task PassOnAsync(
        IApplicationDbContext db,
        EndedRequest ended,
        CancellationToken ct
    )
    {
        List<string> last = await HandOverAsync(db, ended, ct);
        if (
            ended.Action == MassBanAction.Restrict
            && await FindChannelAsync(db, ended.ChannelTwitchId, ct) is { } channelId
        )
            await MarkStandingRestrictionsAsync(db, channelId, last, ct);
    }

    private static Task<Guid?> FindChannelAsync(
        IApplicationDbContext db,
        string channelTwitchId,
        CancellationToken ct
    ) =>
        db
            .Channels.IgnoreQueryFilters()
            .Where(channel => channel.TwitchChannelId == channelTwitchId)
            .Select(channel => (Guid?)channel.Id)
            .FirstOrDefaultAsync(ct);

    // A later list found the account held by the ended request, so it takes over, as in a take-back. A list that came
    // before the request found a ban or restriction of the channel itself. Returns the accounts no other list holds.
    private static async Task<List<string>> HandOverAsync(
        IApplicationDbContext db,
        EndedRequest ended,
        CancellationToken ct
    )
    {
        List<string> placed = [.. ended.Placed.Keys];
        List<MassBanBatchTarget> heldElsewhere = await db
            .MassBanBatches.Where(other =>
                other.Id != ended.Id
                && other.ChannelTwitchId == ended.ChannelTwitchId
                && other.Action == ended.Action
            )
            .SelectMany(other => other.Targets)
            .Where(target => target.Banned && placed.Contains(target.TwitchUserId))
            .ToListAsync(ct);
        IEnumerable<MassBanBatchTarget> later = heldElsewhere.Where(target =>
            target.Error == MassBanTargetMark.HeldBefore && target.ProcessedAt >= ended.RequestedAt
        );
        foreach (MassBanBatchTarget target in later)
            target.TakeOver(ended.Placed[target.TwitchUserId]);
        List<string> onNoList =
        [
            .. placed.Except(heldElsewhere.Select(target => target.TwitchUserId)),
        ];
        HashSet<string> onNuke = await HandToNukesAsync(db, ended, onNoList, ct);
        return [.. onNoList.Except(onNuke)];
    }

    // Returns the accounts that another nuke holds, now that it took over what the ended request placed.
    private static async Task<HashSet<string>> HandToNukesAsync(
        IApplicationDbContext db,
        EndedRequest ended,
        List<string> twitchUserIds,
        CancellationToken ct
    )
    {
        List<NetworkNukeLeg> found = await NetworkNukeLegs.FindAsync(
            db,
            ended.ChannelTwitchId,
            ended.Action,
            twitchUserIds,
            ct
        );
        List<NetworkNukeLeg> others = [.. found.Where(leg => leg.Nuke.Id != ended.Id)];
        foreach (NetworkNukeLeg leg in others)
        {
            DateTime placedAt = ended.Placed[leg.Data.TargetUserId];
            if (!leg.StillHolds && leg.CanTakeOver(placedAt))
                leg.TakeOver(placedAt);
        }
        return [.. others.Where(leg => leg.StillHolds).Select(leg => leg.Data.TargetUserId)];
    }

    // The restriction outlives its list, so the flag itself has to say where it came from. An account that another
    // list holds is not among these: its own end sets the mark.
    private static async Task MarkStandingRestrictionsAsync(
        IApplicationDbContext db,
        Guid channelId,
        List<string> last,
        CancellationToken ct
    )
    {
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
        List<NetworkNukeBatch> ended = await db
            .NetworkNukeBatches.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(nuke => nuke.CreatedAt <= endedBefore)
            .ToListAsync(ct);
        foreach (NetworkNukeBatch nuke in ended)
        {
            // The legs go first: a pass that stops halfway finds the batch again. The ban in the origin channel
            // stays in that channel's own log.
            string nukeMark = nuke.Id.ToString();
            IQueryable<Record> legs = db
                .Records.IgnoreQueryFilters()
                .Where(record =>
                    record.RecordType == ModerationActionRecord.RecordType
                    && record.Data.Contains(nukeMark)
                    && record.Data.Contains(NetworkNukeLegs.RestrictMark)
                );
            await KeepNukedAsync(db, nuke, ct);
            await legs.ExecuteDeleteAsync(ct);
            await db
                .NetworkNukeBatches.IgnoreQueryFilters()
                .Where(batch => batch.Id == nuke.Id)
                .ExecuteDeleteAsync(ct);
        }
        return ended.Count;
    }

    private static async Task KeepNukedAsync(
        IApplicationDbContext db,
        NetworkNukeBatch nuke,
        CancellationToken ct
    )
    {
        foreach (NetworkNukeLeg leg in await NetworkNukeLegs.OfNukeAsync(db, nuke, ct))
        {
            if (!leg.StillHolds)
                continue;
            if (await NetworkNukeLegs.ChannelTwitchIdAsync(db, leg, ct) is not { } channelTwitchId)
                continue;

            EndedRequest ended = new(
                nuke.Id,
                channelTwitchId,
                leg.Action,
                nuke.CreatedAt,
                Placed: new() { [leg.Data.TargetUserId] = leg.PlacedAt }
            );
            await PassOnAsync(db, ended, ct);
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// A list or a nuke that is about to go, in one channel. <see cref="Placed"/> are the accounts it banned or
    /// restricted there itself, with the moment; one that was held before it came is the channel's own.
    /// </summary>
    private sealed record EndedRequest(
        Guid Id,
        string ChannelTwitchId,
        string Action,
        DateTime RequestedAt,
        Dictionary<string, DateTime> Placed
    );
}
