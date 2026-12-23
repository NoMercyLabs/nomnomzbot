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

using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Infrastructure.Commands.Builtins;

/// <summary>
/// !wrongsong — takes back the caller's own song request: by its code (<c>!wrongsong K7QM</c>), by its queue
/// number (<c>!wrongsong 3</c>), or their newest one. A built-in, so every channel has it without hand-making a
/// command. It runs the one <c>song_wrong</c> action as the viewer who typed it; that action answers in chat
/// itself, so the built-in returns no reply of its own.
/// </summary>
public sealed class WrongSongBuiltin(IEnumerable<ICommandAction> actions) : IBuiltinCommand
{
    private const string ActionType = "song_wrong";

    public string BuiltinKey => "wrongsong";
    public string? FeatureArea => BuiltinFeatureAreas.SongRequests;
    public int DefaultCooldownSeconds => 0;
    public int DefaultUserCooldownSeconds => 12;

    // Everyone: the action itself only ever removes the caller's own request.
    public int DefaultMinPermissionLevel => 0;
    public IReadOnlyList<CommandArgument> Arguments => [];

    public Task<Result<string>> ExecuteAsync(
        BuiltinCommandContext context,
        CancellationToken ct = default
    ) =>
        BuiltinActionRunner.RunAsync(
            actions,
            new ActionDefinition { Type = ActionType },
            context,
            ct
        );
}
