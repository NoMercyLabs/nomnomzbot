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

namespace NomNomzBot.Infrastructure.Platform.Http;

/// <summary>
/// How the bot reaches a Klipy page: Klipy refuses a program with an unknown name, but answers the link-preview
/// crawler of a chat app. Media pop and the chat's GIF pages and link previews ask it the same way.
/// </summary>
public static class KlipyPages
{
    public const string Agent = "Mozilla/5.0 (compatible; Discordbot/2.0; +https://discordapp.com)";

    public static bool IsPageHost(string host) =>
        host.Equals("klipy.com", StringComparison.OrdinalIgnoreCase)
        || host.Equals("www.klipy.com", StringComparison.OrdinalIgnoreCase);
}
