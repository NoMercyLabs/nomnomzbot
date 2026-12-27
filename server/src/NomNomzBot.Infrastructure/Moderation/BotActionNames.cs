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
    /// automatic.
    /// </summary>
    public static string? PersonName(
        this IBotModerationMarks marks,
        string provider,
        string targetId,
        string action,
        string? name
    ) =>
        marks.WasIssuedByBot(MarkId(provider, targetId), action) switch
        {
            true => null,
            false => name,
        };

    /// <summary>
    /// The id a mark is kept under. A Twitch mark is the bare id; another platform's id carries its
    /// platform, so it never matches a Twitch viewer with the same number.
    /// </summary>
    public static string MarkId(string provider, string targetId) =>
        provider == AuthEnums.Platform.Twitch ? targetId : $"{provider}:{targetId}";
}
