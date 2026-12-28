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
/// Moves a ban or restriction to another shared ban list or network nuke that holds the account, when its own
/// request goes. The caller saves.
/// </summary>
internal static class MassBanHandOver
{
    /// <summary>
    /// This list answers for the account from now on, so taking it back frees the account. It takes the moment the
    /// ban was placed along: that tells the list's ban from a later one by hand.
    /// </summary>
    public static void TakeOver(this MassBanBatchTarget holder, DateTime placedAt)
    {
        holder.Error = null;
        holder.ProcessedAt = placedAt;
    }

    /// <summary>
    /// Gives the account to a request that still stands; false when there is none, so the account can go free. A
    /// list that met the account before this ban or restriction met one of the channel itself.
    /// </summary>
    public static async Task<bool> ToStandingRequestAsync(
        IApplicationDbContext db,
        PlacedHold hold,
        CancellationToken ct
    )
    {
        MassBanBatchTarget? list = await StandingOnLists(db, hold, hold.Action)
            .FirstOrDefaultAsync(ct);
        if (list is not null)
        {
            list.TakeOver(hold.PlacedAt);
            return true;
        }

        List<NetworkNukeLeg> nuked = await StandingOnNukesAsync(db, hold, hold.Action, ct);
        if (nuked.Count == 0)
            return false;
        nuked[0].TakeOver(hold.PlacedAt);
        return true;
    }

    /// <summary>
    /// Finds the list or nuke that still bans the account of <paramref name="ban"/>, as a
    /// <see cref="MassBanHolders"/>; null when there is none. One that only noted the account takes the ban over.
    /// One that banned it by itself keeps its own moment: the take-back tells its ban from one by hand with it.
    /// </summary>
    public static async Task<string?> KeepBanAsync(
        IApplicationDbContext db,
        PlacedHold ban,
        CancellationToken ct
    )
    {
        List<MassBanBatchTarget> lists = await StandingOnLists(db, ban, MassBanAction.Ban)
            .ToListAsync(ct);
        if (lists.Count > 0)
        {
            if (!lists.Exists(held => held.Error is null))
                lists[0].TakeOver(ban.PlacedAt);
            return MassBanHolders.List;
        }

        List<NetworkNukeLeg> nuked = await NetworkNukeLegs.FindAsync(
            db,
            ban.ChannelTwitchId,
            MassBanAction.Ban,
            [ban.TwitchUserId],
            ct
        );
        List<NetworkNukeLeg> answering =
        [
            .. nuked.Where(leg => leg.StillHolds || leg.CanTakeOver(ban.PlacedAt)),
        ];
        NetworkNukeLeg? holder = (await WithoutUnbannedAsync(db, answering, ct))
            .OrderByDescending(leg => leg.StillHolds)
            .FirstOrDefault();
        if (holder is null)
            return null;
        if (!holder.StillHolds)
            holder.TakeOver(ban.PlacedAt);
        return MassBanHolders.Nuke;
    }

    /// <summary>
    /// This account on every other list that still stands and does <paramref name="action"/> in the channel of the
    /// hold.
    /// </summary>
    public static IQueryable<MassBanBatchTarget> StandingOnLists(
        IApplicationDbContext db,
        PlacedHold hold,
        string action
    ) =>
        HeldByOtherLists(db, hold.RequestId, hold.ChannelTwitchId, [action])
            .Where(held => held.TwitchUserId == hold.TwitchUserId && held.NextAttemptAt == null)
            .Where(held =>
                held.Error == null
                || (held.Error == MassBanTargetMark.HeldBefore && held.ProcessedAt >= hold.PlacedAt)
            );

    /// <summary>The same for the other nukes.</summary>
    public static async Task<List<NetworkNukeLeg>> StandingOnNukesAsync(
        IApplicationDbContext db,
        PlacedHold hold,
        string action,
        CancellationToken ct
    )
    {
        List<NetworkNukeLeg> nuked = await NetworkNukeLegs.FindAsync(
            db,
            hold.ChannelTwitchId,
            action,
            [hold.TwitchUserId],
            ct
        );
        return
        [
            .. nuked.Where(leg => leg.Nuke.Id != hold.RequestId && leg.CanTakeOver(hold.PlacedAt)),
        ];
    }

    /// <summary>
    /// Notes on a new list that an older list or nuke already holds the account, so nothing is asked of Twitch. When
    /// the older one goes, <see cref="ToStandingRequestAsync"/> finds this note.
    /// </summary>
    public static void NoteAsHeld(this MassBanBatchTarget target, DateTime at)
    {
        target.Banned = true;
        target.Error = MassBanTargetMark.HeldBefore;
        target.NextAttemptAt = null;
        target.ProcessedAt = at;
    }

    /// <summary>
    /// Which of these accounts a list or nuke other than <paramref name="requestId"/> holds in the channel for a
    /// request with that action: a ban holds an account for a restriction too. A null id leaves none out.
    /// </summary>
    public static async Task<HashSet<string>> FindPlacedByOthersAsync(
        IApplicationDbContext db,
        Guid? requestId,
        (string TwitchId, string Action) channel,
        IReadOnlyCollection<string> twitchUserIds,
        CancellationToken ct
    )
    {
        List<string> holding = (channel.Action == MassBanAction.Restrict) switch
        {
            true => [MassBanAction.Restrict, MassBanAction.Ban],
            false => [channel.Action],
        };
        HashSet<string> placed = await PlacedByLists(
                HeldByOtherLists(db, requestId, channel.TwitchId, holding),
                twitchUserIds
            )
            .ToHashSetAsync(ct);
        foreach (string action in holding)
            placed.UnionWith(
                await PlacedByNukesAsync(db, (channel.TwitchId, action), twitchUserIds, ct)
            );
        return placed;
    }

    /// <summary>
    /// What bans each of these accounts in the channel now, as a <see cref="MassBanHolders"/>; an account that
    /// nothing bans is left out. The number of reads does not grow with the accounts.
    /// </summary>
    public static async Task<Dictionary<string, string>> FindBanHoldersAsync(
        IApplicationDbContext db,
        string channelTwitchId,
        IReadOnlyCollection<string> twitchUserIds,
        CancellationToken ct
    )
    {
        HashSet<string> nuked = await PlacedByNukesAsync(
            db,
            (channelTwitchId, MassBanAction.Ban),
            twitchUserIds,
            ct
        );
        List<string> listed = await PlacedByLists(
                HeldByOtherLists(db, requestId: null, channelTwitchId, [MassBanAction.Ban]),
                twitchUserIds
            )
            .ToListAsync(ct);
        Dictionary<string, string> holders = nuked.ToDictionary(id => id, _ => MassBanHolders.Nuke);
        foreach (string id in listed)
            holders[id] = MassBanHolders.List;
        return holders;
    }

    // A list that only noted the account did not place the ban.
    private static IQueryable<string> PlacedByLists(
        IQueryable<MassBanBatchTarget> lists,
        IReadOnlyCollection<string> twitchUserIds
    ) =>
        lists
            .Where(held =>
                twitchUserIds.Contains(held.TwitchUserId)
                && (held.Error == null || held.Error != MassBanTargetMark.HeldBefore)
            )
            .Select(held => held.TwitchUserId);

    private static async Task<HashSet<string>> PlacedByNukesAsync(
        IApplicationDbContext db,
        (string TwitchId, string Action) channel,
        IReadOnlyCollection<string> twitchUserIds,
        CancellationToken ct
    )
    {
        List<NetworkNukeLeg> nuked = await NetworkNukeLegs.FindAsync(
            db,
            channel.TwitchId,
            channel.Action,
            twitchUserIds,
            ct
        );
        List<NetworkNukeLeg> holding = await WithoutUnbannedAsync(
            db,
            [.. nuked.Where(leg => leg.StillHolds)],
            ct
        );
        return [.. holding.Select(leg => leg.Data.TargetUserId)];
    }

    // An unban by hand clears the mark on a list; the ban of a nuke has only the history to tell.
    private static async Task<List<NetworkNukeLeg>> WithoutUnbannedAsync(
        IApplicationDbContext db,
        List<NetworkNukeLeg> legs,
        CancellationToken ct
    )
    {
        List<NetworkNukeLeg> kept = [.. legs.Where(leg => leg.Action != MassBanAction.Ban)];
        IEnumerable<IGrouping<Guid, NetworkNukeLeg>> bansByChannel = legs.Where(leg =>
                leg.Action == MassBanAction.Ban
            )
            .GroupBy(leg => leg.Nuke.OriginBroadcasterId);
        foreach (IGrouping<Guid, NetworkNukeLeg> bans in bansByChannel)
        {
            Dictionary<string, DateTime> unbannedAt = await MassBanAccountFacts.LastUnbannedAtAsync(
                db,
                bans.Key,
                [.. bans.Select(leg => leg.Data.TargetUserId).Distinct()],
                ct
            );
            kept.AddRange(
                bans.Where(leg =>
                    !unbannedAt.TryGetValue(leg.Data.TargetUserId, out DateTime at)
                    || at <= leg.PlacedAt
                )
            );
        }
        return kept;
    }

    private static IQueryable<MassBanBatchTarget> HeldByOtherLists(
        IApplicationDbContext db,
        Guid? requestId,
        string channelTwitchId,
        List<string> actions
    ) =>
        db
            .MassBanBatches.Where(other =>
                other.Id != requestId
                && other.ChannelTwitchId == channelTwitchId
                && actions.Contains(other.Action)
            )
            .SelectMany(other => other.Targets)
            .Where(target => target.Banned);
}

/// <summary>
/// One account that a list or nuke banned or restricted in a channel, and when. <see cref="Action"/> is a
/// <see cref="MassBanAction"/>.
/// </summary>
internal sealed record PlacedHold(
    Guid RequestId,
    string ChannelTwitchId,
    string Action,
    string TwitchUserId,
    DateTime PlacedAt
);
