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

/// <summary>
/// What a started run did. A run that starts always returns an outcome, also when it failed.
/// <paramref name="Refused"/> is true when the command told the caller their role may not use it.
/// <paramref name="FailureReply"/> is what to answer a failed run with, when the run named its reason.
/// <paramref name="Shown"/> counts what viewers saw or heard, where the invoker can tell.
/// </summary>
public sealed record InvocationOutcome(
    bool Succeeded,
    string? Output,
    string? Error,
    bool Refused = false,
    string? FailureReply = null,
    EventResponseOutcome? Shown = null
);
