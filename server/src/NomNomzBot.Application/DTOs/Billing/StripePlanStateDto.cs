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

/// <summary>What Stripe says about a subscription: over, or set to end, and when it ends.</summary>
public sealed record StripePlanStateDto(
    bool HasEnded,
    bool CancelAtPeriodEnd,
    DateTimeOffset? EndsAt
);
