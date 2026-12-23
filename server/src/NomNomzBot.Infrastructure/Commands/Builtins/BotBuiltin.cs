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
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Infrastructure.Commands.Builtins;

/// <summary>
/// <c>!bot</c> — the bot introduces itself to viewers, with a link to its website. The line names NomNomzBot and
/// not the account it speaks with, so it is also right for a channel that uses its own bot account.
/// </summary>
public sealed class BotBuiltin(IBuiltinResponseComposer composer) : IBuiltinCommand
{
    private const string Website = "https://nomnomz.bot";

    public string BuiltinKey => "bot";
    public int DefaultCooldownSeconds => 60;
    public int DefaultMinPermissionLevel => 0;
    public IReadOnlyList<CommandArgument> Arguments => [];

    public async Task<Result<string>> ExecuteAsync(
        BuiltinCommandContext context,
        CancellationToken ct = default
    )
    {
        string message = await composer.ComposeAsync(
            new()
            {
                BroadcasterId = context.BroadcasterId,
                Personality = context.Personality,
                BuiltinKey = BuiltinResponseSlots.Bot.Key,
                Slot = BuiltinResponseSlots.Bot.Introduction,
                NeutralFallback =
                    "Hi, I'm NomNomzBot, a free chat bot for live streamers. Meet me here: {bot.link}",
                Variables = new Dictionary<string, string> { ["bot.link"] = Website },
            },
            ct
        );
        return Result.Success(message);
    }
}
