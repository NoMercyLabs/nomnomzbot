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

namespace NomNomzBot.Infrastructure.Moderation.MassBan;

/// <summary>
/// Decides how many bans the next mass-ban tick may send, from Twitch's <c>Ratelimit-Remaining</c> and
/// <c>Ratelimit-Reset</c> response headers. Pure: no clock, no I/O.
/// </summary>
internal static class BanPacing
{
    private const double ReserveFraction = 0.10;

    /// <param name="remaining">Points left in the bucket (<c>Ratelimit-Remaining</c>), or null when unknown.</param>
    /// <param name="resetUnixSeconds">Bucket refill time (<c>Ratelimit-Reset</c>), or null when unknown.</param>
    /// <param name="defaultPerTick">The normal tick size; also the upper cap.</param>
    /// <returns>A count between 1 and <paramref name="defaultPerTick"/>.</returns>
    public static int NextTickSize(int? remaining, long? resetUnixSeconds, int defaultPerTick)
    {
        if (remaining is null)
            return defaultPerTick;

        int usable = (int)Math.Floor(remaining.Value * (1.0 - ReserveFraction));
        return Math.Clamp(usable, 1, defaultPerTick);
    }
}
