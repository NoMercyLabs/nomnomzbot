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

namespace NomNomzBot.Infrastructure.Discord;

/// <summary>
/// The pipeline actions that post or change roles on a linked Discord server. Each is dead the moment the link is
/// gone, so every disconnect preview counts all of them.
/// </summary>
internal static class DiscordPostingActionTypes
{
    public static readonly string[] All =
    [
        "send_discord_message",
        "send_discord_notification",
        "discord_role",
        "discord_role_button",
    ];
}
