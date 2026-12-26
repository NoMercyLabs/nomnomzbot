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
using NomNomzBot.Application.Identity.Dtos;

namespace NomNomzBot.Application.Identity.Services;

/// <summary>The guide in which a streamer picks who speaks in chat.</summary>
public interface IChannelBotSetupService
{
    /// <summary>
    /// What the guide shows now. A channel that connected its own bot counts as chosen. Asks Twitch about the
    /// moderator role only after a choice, because that check may give the shared bot the role.
    /// </summary>
    Task<Result<ChannelBotSetupDto>> GetAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Stores who speaks and lets it take effect at once: the shared bot joins, or the bot that was there
    /// leaves. A connected own bot is signed out first. Null means nobody speaks until the next choice.
    /// </summary>
    Task<Result> ChooseAsync(
        Guid broadcasterId,
        string? choice,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Sends one fixed line as the channel's own bot. <c>IChatSenderPolicy</c> decides who may, so the shared
    /// bot never says a line on request.
    /// </summary>
    Task<Result> SayHelloAsync(
        Guid callerId,
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    );
}
