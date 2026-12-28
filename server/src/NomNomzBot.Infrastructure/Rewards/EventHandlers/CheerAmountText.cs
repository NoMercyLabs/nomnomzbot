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

using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Rewards.Events;

namespace NomNomzBot.Infrastructure.Rewards.EventHandlers;

/// <summary>What a cheer was worth in the words of its platform: "100 bits", "100 Kicks" or "$5.50".</summary>
internal static class CheerAmountText
{
    public static string Of(CheerEvent cheer) =>
        cheer switch
        {
            { AmountDisplay: { Length: > 0 } price } => price,
            // Without a price the number is money in cents, which must never read as a count.
            { Provider: AuthEnums.Platform.YouTube } => "a Super Chat",
            { Provider: AuthEnums.Platform.Kick } => $"{cheer.Bits} Kicks",
            _ => $"{cheer.Bits} bits",
        };
}
