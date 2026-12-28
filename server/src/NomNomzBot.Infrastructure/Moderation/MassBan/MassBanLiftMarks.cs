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

/// <summary>Marks an account on every kept list of a channel as lifted by hand. The caller saves.</summary>
internal static class MassBanLiftMarks
{
    public static async Task MarkAsync(
        IApplicationDbContext db,
        string channelTwitchId,
        string twitchUserId,
        CancellationToken ct
    )
    {
        // An account whose list is being taken back (it has a next attempt) is not lifted by hand.
        List<MassBanBatchTarget> restricted = await db
            .MassBanBatches.Where(batch =>
                batch.ChannelTwitchId == channelTwitchId && batch.Action == MassBanAction.Restrict
            )
            .SelectMany(batch => batch.Targets)
            .Where(target =>
                target.TwitchUserId == twitchUserId && target.Banned && target.NextAttemptAt == null
            )
            .ToListAsync(ct);
        foreach (MassBanBatchTarget target in restricted)
        {
            target.Banned = false;
            target.Error = MassBanTargetMark.LiftedByHand;
        }
    }
}
