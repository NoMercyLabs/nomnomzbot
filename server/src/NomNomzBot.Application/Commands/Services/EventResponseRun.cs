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

namespace NomNomzBot.Application.Commands.Services;

/// <summary>Why a person runs a configured event response by hand.</summary>
public enum EventResponseRun
{
    /// <summary>A test: every step runs, as for the real event. Its values are sample values.</summary>
    Test,

    /// <summary>A past event shown again: a step that pays, takes, bans or changes anything is skipped.</summary>
    Replay,
}
