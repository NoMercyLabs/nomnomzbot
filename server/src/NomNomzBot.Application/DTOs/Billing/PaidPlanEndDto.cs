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

namespace NomNomzBot.Application.DTOs.Billing;

/// <summary>
/// The paid plan of a channel that is deleted, or is about to be. <c>State</c> is one of
/// <see cref="PaidPlanEndStates"/>; <c>EndsAt</c> is empty when Stripe never told us the paid period.
/// </summary>
public sealed record PaidPlanEndDto(string Name, string State, DateTime? EndsAt);
