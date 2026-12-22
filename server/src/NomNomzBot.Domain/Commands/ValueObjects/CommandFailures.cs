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

namespace NomNomzBot.Domain.Commands.ValueObjects;

/// <summary>Why a command run broke, as named on <see cref="CommandOutcome.Failure"/>.</summary>
public static class CommandFailures
{
    /// <summary>The command's own work failed (an error, a broken pipeline step).</summary>
    public const string Error = "error";

    /// <summary>The command worked, but its reply never reached chat.</summary>
    public const string ReplyNotSent = "reply_not_sent";

    /// <summary>The command has nothing set up to run.</summary>
    public const string NothingRan = "nothing_ran";
}
