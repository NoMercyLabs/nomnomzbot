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

namespace NomNomzBot.Domain.Moderation.Entities;

/// <summary>The fixed notes <see cref="MassBanBatchTarget.Error"/> can hold: a known outcome, not a failure.</summary>
public static class MassBanTargetMark
{
    /// <summary>The account was already banned or restricted here before the list came; taking the list back leaves it.</summary>
    public const string HeldBefore = "held_before";

    /// <summary>A moderator of the channel lifted the restriction, so no later list puts it back.</summary>
    public const string LiftedByHand = "lifted_by_hand";

    /// <summary>The list was taken back and the account is free here.</summary>
    public const string TakenBack = "taken_back";

    /// <summary>The list was taken back, but another list still holds the account here.</summary>
    public const string OnAnotherList = "on_another_list";

    /// <summary>The notes of an account the list does not hold (any more), so it is no failure.</summary>
    public static IReadOnlyCollection<string> Released { get; } =
    [LiftedByHand, TakenBack, OnAnotherList];
}
