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

namespace NomNomzBot.Application.Commands.Builtin;

/// <summary>
/// Whether a built-in's feature area is active for a channel. Inactive carries the reason a dashboard shows;
/// chat never sees it.
/// </summary>
public sealed record FeatureAreaStatus(bool IsActive, string? Reason)
{
    public static FeatureAreaStatus Active { get; } = new(true, null);

    public static FeatureAreaStatus Inactive(string reason) => new(false, reason);
}
