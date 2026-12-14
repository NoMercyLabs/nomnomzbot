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

namespace NomNomzBot.Application.Abstractions.Platform;

/// <summary>
/// The feature flags the dashboard may read. A flag outside this list never leaves the server.
/// A new client-visible flag is a new entry here, not a new route.
/// </summary>
public static class ClientVisibleFlags
{
    /// <summary>The visual editor. Off unless the flag is defined and on for the channel.</summary>
    public const string VisualEditor = "visual-editor";

    public static readonly IReadOnlyList<string> Keys = [VisualEditor];
}
