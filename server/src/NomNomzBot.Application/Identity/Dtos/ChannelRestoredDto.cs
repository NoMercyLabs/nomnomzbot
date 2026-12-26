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

using NomNomzBot.Application.DTOs.Billing;

namespace NomNomzBot.Application.Identity.Dtos;

/// <summary>
/// A channel that is back: its settings and overlays work, these accounts must be connected again. A restore
/// never starts the paid plan again; <c>PaidPlan</c> says what happens to the plan the channel was deleted with.
/// </summary>
public sealed record ChannelRestoredDto(
    IReadOnlyList<string> AccountsToReconnect,
    PaidPlanEndDto? PaidPlan = null
);
