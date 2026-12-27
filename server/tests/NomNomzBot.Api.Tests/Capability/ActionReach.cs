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

namespace NomNomzBot.Api.Tests.Capability;

/// <summary>How a write route is reached from a pipeline: by a step, or not at all for one reason.</summary>
public sealed record ActionReach
{
    private ActionReach() { }

    public string? Step { get; private init; }

    public NoStepReason? Reason { get; private init; }

    public StepPlanRow? PlanRow { get; private init; }

    public static ActionReach By(string step) => new() { Step = step };

    public static ActionReach Without(NoStepReason reason) => new() { Reason = reason };

    public static ActionReach Missing(StepPlanRow planRow) =>
        new() { Reason = NoStepReason.NotBuiltYet, PlanRow = planRow };
}
