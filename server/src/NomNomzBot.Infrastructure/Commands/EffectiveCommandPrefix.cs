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

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>
/// The prefix a channel command is typed with: its own custom one, none, or the channel's. The dispatcher, the
/// save check, the command lists and the bot's notices all read it here, so they name the same trigger.
/// </summary>
internal static class EffectiveCommandPrefix
{
    public static string Of(string prefixMode, string? customPrefix, string channelPrefix) =>
        prefixMode switch
        {
            "Custom" => customPrefix ?? string.Empty,
            "None" => string.Empty,
            _ => channelPrefix,
        };
}
