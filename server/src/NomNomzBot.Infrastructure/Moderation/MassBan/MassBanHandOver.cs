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
        MassBanBatchTarget? list = await HeldByOtherLists(
                db,
                hold.RequestId,
                hold.ChannelTwitchId,
                hold.Action
            )
            .Where(held => held.TwitchUserId == hold.TwitchUserId && held.NextAttemptAt == null)
            .FirstOrDefaultAsync(
                held =>
                    held.Error == null
                    || (
                        held.Error == MassBanTargetMark.HeldBefore
                        && held.ProcessedAt >= hold.PlacedAt
                    ),
                ct
            );
        if (list is not null)
        {
            list.TakeOver(hold.PlacedAt);
            return true;
        }

        List<NetworkNukeLeg> nuked = await NetworkNukeLegs.FindAsync(
            db,
            hold.ChannelTwitchId,
            hold.Action,
            [hold.TwitchUserId],
            ct
        );
        NetworkNukeLeg? leg = nuked.Find(other =>
            other.Nuke.Id != hold.RequestId && other.CanTakeOver(hold.PlacedAt)
        );
        leg?.TakeOver(hold.PlacedAt);
        return leg is not null;
    }

    /// <summary>
    /// Notes on a new list that an older list or nuke already holds the account, so nothing is asked of Twitch. When
    /// the older one goes, <see cref="ToStandingRequestAsync"/> finds this note.
    /// </summary>
    public static void NoteAsHeld(this MassBanBatchTarget target, DateTime at)
    {
        target.Banned = true;
        target.Error = MassBanTargetMark.HeldBefore;
        target.ProcessedAt = at;
    }

    /// <summary>
    /// Which of these accounts a list or nuke other than <paramref name="requestId"/> banned or restricted in the
    /// channel. A null id leaves none out.
    /// </summary>
    public static async Task<HashSet<string>> FindPlacedByOthersAsync(
        IApplicationDbContext db,
        Guid? requestId,
        (string TwitchId, string Action) channel,
        IReadOnlyCollection<string> twitchUserIds,
        CancellationToken ct
    )
    {
        HashSet<string> placed = await HeldByOtherLists(
                db,
                requestId,
                channel.TwitchId,
                channel.Action
            )
            .Where(held =>
                twitchUserIds.Contains(held.TwitchUserId)
                && (held.Error == null || held.Error != MassBanTargetMark.HeldBefore)
            )
            .Select(held => held.TwitchUserId)
            .ToHashSetAsync(ct);
        List<NetworkNukeLeg> nuked = await NetworkNukeLegs.FindAsync(
            db,
            channel.TwitchId,
            channel.Action,
            twitchUserIds,
            ct
        );
        placed.UnionWith(nuked.Where(leg => leg.StillHolds).Select(leg => leg.Data.TargetUserId));
        return placed;
    }

    private static IQueryable<MassBanBatchTarget> HeldByOtherLists(
        IApplicationDbContext db,
        Guid? requestId,
        string channelTwitchId,
        string action
    ) =>
        db
            .MassBanBatches.Where(other =>
                other.Id != requestId
                && other.ChannelTwitchId == channelTwitchId
                && other.Action == action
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
