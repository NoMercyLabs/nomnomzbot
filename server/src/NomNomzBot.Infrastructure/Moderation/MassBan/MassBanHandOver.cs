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

using NomNomzBot.Domain.Moderation.Entities;

namespace NomNomzBot.Infrastructure.Moderation.MassBan;

/// <summary>Moves a ban or restriction to another list that holds the account, when its own list goes.</summary>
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
}
