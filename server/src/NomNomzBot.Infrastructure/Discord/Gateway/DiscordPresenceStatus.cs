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

using NomNomzBot.Application.Contracts.Discord;

namespace NomNomzBot.Infrastructure.Discord.Gateway;

/// <inheritdoc cref="IDiscordPresenceStatus" />
public sealed class DiscordPresenceStatus : IDiscordPresenceStatus
{
    public const string Off = "off";
    public const string Connecting = "connecting";
    public const string Connected = "connected";
    public const string IntentsDisabled = "intents_disabled";

    private const string IntentsNotice =
        "Live members are not posted yet. Turn on Presence Intent and Server Members Intent for the bot in the Discord Developer Portal.";

    private volatile string _state = Off;

    public DiscordPresenceStatusDto Current =>
        new(_state, _state == IntentsDisabled ? IntentsNotice : null);

    public void Set(string state) => _state = state;
}
