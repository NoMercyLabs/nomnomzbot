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

namespace NomNomzBot.Api.Hubs.Access;

/// <summary>What one connection receives of one channel.</summary>
/// <param name="Classes">The event classes joined; empty for a base-only or viewer-chat watch.</param>
/// <param name="ViewerChat">Whether the viewer chat group is joined.</param>
/// <param name="Dashboard">Whether the channel's base group is joined.</param>
/// <param name="CheckedMarks">The access rows seen at the last check; null until the first one.</param>
public sealed record ChannelWatch(
    IReadOnlyList<string> Classes,
    bool ViewerChat,
    bool Dashboard,
    string? CheckedMarks = null
);
