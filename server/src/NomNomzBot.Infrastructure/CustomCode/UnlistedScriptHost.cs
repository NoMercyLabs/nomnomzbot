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

namespace NomNomzBot.Infrastructure.CustomCode;

/// <summary>One saved script that calls a literal https host its own channel has not put on its allowed list.</summary>
public sealed record UnlistedScriptHost(
    Guid BroadcasterId,
    Guid ScriptId,
    string ScriptName,
    string Host,
    DateTime SavedAt
);
