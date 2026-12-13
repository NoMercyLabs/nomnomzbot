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

namespace NomNomzBot.Infrastructure.MediaPop;

/// <summary>The names the Media Pop widget, its pipeline action and its widget event share.</summary>
public static class MediaPopSurface
{
    /// <summary>The catalogue (natural) key of the channel's media pop widget.</summary>
    public const string WidgetKey = "media_pop";

    /// <summary>The widget event type every pop is pushed as.</summary>
    public const string EventType = "media_pop_show";

    /// <summary>The pipeline action type that shows one pop.</summary>
    public const string ActionType = "show_media";
}
