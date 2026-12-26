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

/// <summary>The states of a <see cref="PaidPlanEndDto"/>.</summary>
public static class PaidPlanEndStates
{
    /// <summary>Stripe can still charge the plan again.</summary>
    public const string Running = "running";

    /// <summary>Stripe ends the plan on the date, without a new charge.</summary>
    public const string Ending = "ending";

    /// <summary>The plan ended while the channel was deleted.</summary>
    public const string Ended = "ended";
}
