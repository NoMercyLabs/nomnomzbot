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

namespace NomNomzBot.Application.Commands.Builtin;

/// <summary>
/// The one check every dispatch path runs before a built-in answers: is the command's feature area active
/// for the channel? A base, reserved or always-on command is always active.
/// </summary>
public interface IBuiltinFeatureGate
{
    Task<FeatureAreaStatus> CheckAsync(
        IBuiltinCommand builtin,
        Guid broadcasterId,
        CancellationToken ct = default
    );
}
