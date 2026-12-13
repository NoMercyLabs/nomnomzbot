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

namespace NomNomzBot.Domain.Stream.AdScheduler;

/// <summary>A big moment after which no ad should run for the hold-off time.</summary>
public enum AdHoldOffKind
{
    Raid = 0,
    HypeTrain = 1,
    SubBurst = 2,
    Goal = 3,
}
