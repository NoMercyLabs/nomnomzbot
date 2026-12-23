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

using System.Text.Json;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Infrastructure.Stream.Clips;

namespace NomNomzBot.Infrastructure.Commands.Builtins;

/// <summary>
/// !soclip — the regular shoutout (same step, same queue and rate limits, announcement and TTS) plus a random
/// clip of the target on the clip overlay. It has no feature area on purpose: with the overlay closed it still
/// runs the plain shoutout, and only the listing hides it (<see cref="IsAvailableToAsync"/>).
/// </summary>
public sealed class SoClipBuiltin(IEnumerable<ICommandAction> actions, IShoutoutClipPlayer player)
    : IBuiltinCommand
{
    private const string ActionType = "shoutout";

    public string BuiltinKey => "soclip";
    public int DefaultCooldownSeconds => 0;

    // Moderators and up, the level of a hand-made !so.
    public int DefaultMinPermissionLevel => 10;
    public IReadOnlyList<CommandArgument> Arguments => [CommandArgument.User(required: true)];

    public Task<bool> IsAvailableToAsync(
        BuiltinCommandContext context,
        CancellationToken ct = default
    ) => player.IsAvailableAsync(context.BroadcasterId, ct);

    public async Task<Result<string>> ExecuteAsync(
        BuiltinCommandContext context,
        CancellationToken ct = default
    )
    {
        string target = MentionParser.ParseUserMention(context.Args);
        if (string.IsNullOrWhiteSpace(target))
            return Result.Success($"Usage: {context.CommandPrefix}soclip @channel");

        return await BuiltinActionRunner.RunAsync(
            actions,
            new ActionDefinition
            {
                Type = ActionType,
                Parameters = new()
                {
                    ["user_id"] = JsonSerializer.SerializeToElement(target),
                    ["tts"] = JsonSerializer.SerializeToElement(true),
                    ["clip"] = JsonSerializer.SerializeToElement(true),
                },
            },
            context,
            ct
        );
    }
}
