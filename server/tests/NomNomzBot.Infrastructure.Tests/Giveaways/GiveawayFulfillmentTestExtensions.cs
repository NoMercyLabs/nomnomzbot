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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Giveaways.Entities;
using NomNomzBot.Infrastructure.Giveaways;

namespace NomNomzBot.Infrastructure.Tests.Giveaways;

internal static class GiveawayFulfillmentTestExtensions
{
    /// <summary>The draw's two legs in one call: set the prize aside, then send it out.</summary>
    public static async Task<Result> FulfillAsync(
        this GiveawayFulfillment fulfillment,
        Giveaway giveaway,
        GiveawayWinner winner
    )
    {
        Result reserved = await fulfillment.ReserveAsync(giveaway, winner);
        if (reserved.IsFailure)
            return reserved;
        await fulfillment.DeliverAsync(giveaway, winner);
        return reserved;
    }
}
