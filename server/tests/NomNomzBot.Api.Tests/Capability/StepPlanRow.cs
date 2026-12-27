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

/// <summary>The plan rows that add missing pipeline steps. The number is the WP-DOC number.</summary>
public enum StepPlanRow
{
    /// <summary>WP-DOC-205: polls, predictions, ads, clips, markers, canceling a raid.</summary>
    LiveTools = 205,

    /// <summary>WP-DOC-206: unban, chat modes, shield, lockdown, moderators, VIPs, blocked terms.</summary>
    Moderation = 206,

    /// <summary>WP-DOC-207: speech playback, rewards, on and off switches, the order of the song queue.</summary>
    SpeechRewardsSwitches = 207,

    /// <summary>WP-DOC-208: everything that is left.</summary>
    Rest = 208,
}
