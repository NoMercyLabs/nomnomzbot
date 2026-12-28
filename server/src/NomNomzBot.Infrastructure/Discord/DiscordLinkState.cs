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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Discord.Entities;

namespace NomNomzBot.Infrastructure.Discord;

/// <summary>
/// Says whether the bot may act on a linked Discord server: the server admin approved the link and the streamer
/// has it switched on. Each reason to refuse has one text, used by every step and service that acts there.
/// </summary>
internal static class DiscordLinkState
{
    private const string Approved = "approved";
    private const string InactiveCode = "DISCORD_LINK_INACTIVE";

    /// <summary>Success when the bot may act on this server; otherwise the reason, in the streamer's words.</summary>
    public static Result RequireActive(DiscordGuildConnection? link) =>
        link switch
        {
            null => Result.Failure(
                "This Discord server is not linked to the channel.",
                "DISCORD_SERVER_NOT_LINKED"
            ),
            { ServerConsentStatus: not Approved } => Result.Failure(
                "The Discord server admin has not approved this link, or revoked it.",
                InactiveCode
            ),
            { StreamerEnabled: false } => Result.Failure(
                "This Discord server link is switched off in the Discord integration settings.",
                InactiveCode
            ),
            _ => Result.Success(),
        };
}
