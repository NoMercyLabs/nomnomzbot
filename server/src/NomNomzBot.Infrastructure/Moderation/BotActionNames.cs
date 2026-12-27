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

using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Moderation;

internal static class BotActionNames
{
    /// <summary>
    /// The name to record for an action: null when the bot took it on its own, so the history reads it as
    /// automatic. Only Twitch actions are marked.
    /// </summary>
    public static string? PersonName(
        this IBotModerationMarks marks,
        string provider,
        string targetId,
        string action,
        string? name
    ) =>
        (provider == AuthEnums.Platform.Twitch && marks.WasIssuedByBot(targetId, action)) switch
        {
            true => null,
            false => name,
        };
}
