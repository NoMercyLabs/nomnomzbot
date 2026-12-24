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

namespace NomNomzBot.Infrastructure.Chat;

/// <summary>
/// Well-known service bots that sit in many chats. A service bot is matched on its whole login, because a
/// person may have a name that ends in "bot".
/// </summary>
internal static class ServiceBots
{
    public static readonly List<string> Logins =
    [
        "autoshoutbot",
        "fossabot",
        "kofistreambot",
        "moobot",
        "nightbot",
        "restreambot",
        "sery_bot",
        "soundalerts",
        "streamdjbot",
        "streamelements",
        "streamlabs",
        "tangiabot",
        "wizebot",
    ];
}
