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

namespace NomNomzBot.Application.Identity.Dtos;

/// <summary>Everything the "who speaks in chat" guide shows for one channel.</summary>
/// <param name="Choice">
/// "own", "shared", "streamer" (the streamer's own account), or null while the streamer has not chosen.
/// </param>
/// <param name="OwnBotAllowed">Whether the plan of this channel includes its own bot.</param>
/// <param name="SharedBot">The shared bot account, or null when none is connected.</param>
/// <param name="SpeakingBot">The bot that speaks here now, or null when the streamer's own account does.</param>
/// <param name="IsModerator">Whether the speaking bot is a moderator here; null while that is not known.</param>
/// <param name="OwnAccount">The streamer's Twitch account, or null when the channel has none.</param>
/// <param name="OwnAccountCanChat">Whether the streamer's Twitch sign-in may write in chat.</param>
public sealed record ChannelBotSetupDto(
    string? Choice,
    bool OwnBotAllowed,
    BotAccountNameDto? SharedBot,
    BotAccountNameDto? SpeakingBot,
    bool? IsModerator,
    BotAccountNameDto? OwnAccount,
    bool OwnAccountCanChat
);
