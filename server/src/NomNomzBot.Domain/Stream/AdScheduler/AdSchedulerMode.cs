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

using System.Text.Json.Serialization;

namespace NomNomzBot.Domain.Stream.AdScheduler;

/// <summary>How far the bot may go with the channel's ads. A channel that never chose is <see cref="Off"/>.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AdSchedulerMode
{
    /// <summary>The bot leaves the ads alone.</summary>
    Off = 0,

    /// <summary>Only the existing warnings (overlays and chat) before an ad.</summary>
    WarnOnly = 1,

    /// <summary>Also snoozes the next ad while chat is busy or after a big moment.</summary>
    DelayOnly = 2,

    /// <summary>Also starts a commercial when chat is quiet and one is due. Needs the explicit opt-in.</summary>
    Full = 3,
}
