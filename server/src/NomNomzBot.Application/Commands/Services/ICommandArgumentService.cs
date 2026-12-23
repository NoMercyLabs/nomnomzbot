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

using NomNomzBot.Application.Commands.Builtin;

namespace NomNomzBot.Application.Commands.Services;

/// <summary>
/// Says what each command takes after its name. A channel's own command is read from its reply text, pipeline
/// or script without running any of them; a built-in declares its own.
/// </summary>
public interface ICommandArgumentService
{
    /// <summary>What each of the channel's own commands takes, by command id.</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<CommandArgument>>> ListForChannelAsync(
        Guid channelId,
        CancellationToken ct = default
    );

    /// <summary>What the built-in with this key takes; empty for an unknown key.</summary>
    IReadOnlyList<CommandArgument> ListForBuiltin(string builtinKey);
}
