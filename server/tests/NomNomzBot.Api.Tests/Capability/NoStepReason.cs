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

/// <summary>Why a write route of a channel has no pipeline step. There is no other valid reason.</summary>
public enum NoStepReason
{
    /// <summary>Connects or cuts an account, a key, a link or a person's access, or repairs the bot's own data.</summary>
    AccountSetup,

    /// <summary>
    /// Makes, changes, tries or deletes something the bot uses later: a command, a rule, a widget, a settings page.
    /// Never something a streamer or moderator does during a stream.
    /// </summary>
    BuildingContent,

    /// <summary>The bill or the plan of the channel.</summary>
    MoneyOrPlan,

    /// <summary>A choice or a copy of a person's own data, made by that person.</summary>
    OwnData,

    /// <summary>
    /// Hits many people or many channels at once, or takes that back. A person decides it on a screen that shows
    /// whom or which channels it reaches.
    /// </summary>
    ManyAtOnce,

    /// <summary>
    /// Changes or decides about one saved note or report. A person reads it first; no trigger can name which one.
    /// </summary>
    ReadFirst,

    /// <summary>
    /// Goes through a web page of the platform that is not made for bots. A pipeline that calls it by itself could
    /// cost the streamer their account.
    /// </summary>
    AccountRisk,

    /// <summary>A step is missing. The entry names the plan row that adds it.</summary>
    NotBuiltYet,
}
