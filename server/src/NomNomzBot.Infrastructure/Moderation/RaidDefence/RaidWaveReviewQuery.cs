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
using NomNomzBot.Domain.Moderation.Entities;

namespace NomNomzBot.Infrastructure.Moderation.RaidDefence;

/// <summary>Which raid waves a person still has to look at. The chat banner and the notice inbox both read this.</summary>
public static class RaidWaveReviewQuery
{
    /// <summary>How long a watch-only wave stays in view, long enough to cover one stream.</summary>
    private static readonly TimeSpan WatchOnlyWindow = TimeSpan.FromHours(24);

    /// <summary>
    /// The waves of one channel that hold accounts back, and the recent waves in which the bot only watched,
    /// newest first.
    /// </summary>
    public static IQueryable<RaidWave> ForReview(
        this IQueryable<RaidWave> waves,
        Guid broadcasterId,
        DateTime now
    )
    {
        DateTime since = now - WatchOnlyWindow;
        return waves
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(wave =>
                wave.BroadcasterId == broadcasterId && wave.State != RaidWaveStates.Released
            )
            .Where(wave =>
                wave.Members.Any(member => member.ReleasedAt == null)
                || (
                    wave.OpenedAt >= since
                    && wave.Members.Any()
                    && wave.Members.All(member => member.ReleasedBy == RaidWaveMember.WatchOnly)
                )
            )
            .OrderByDescending(wave => wave.OpenedAt);
    }
}
