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

namespace NomNomzBot.Application.Contracts.Discord;

/// <summary>
/// One member's presence in one guild, reduced to what live-member posting needs. <see cref="TwitchLogin"/> is
/// set only when the member has a Streaming (purple) activity that points at twitch.tv, which Discord shows only
/// for a member who linked Twitch. <see cref="StartedAt"/> is when Discord added that activity; the socket
/// client does not expose it, so it can be null and the service then tells streams apart by the open post row.
/// </summary>
public sealed record DiscordPresenceUpdate(
    string GuildId,
    string UserId,
    string? Username,
    string? TwitchLogin,
    string? StreamUrl,
    string? StreamTitle,
    string? GameName,
    DateTimeOffset? StartedAt
)
{
    public bool IsStreamingOnTwitch => TwitchLogin is not null;
}

/// <summary>Handles the Discord presence feed: live role and go-live post for streaming guild members.</summary>
public interface IDiscordPresenceService
{
    Task HandleAsync(DiscordPresenceUpdate update, CancellationToken ct = default);
}

/// <summary>Current state of the presence gateway, read by the dashboard and written by the gateway host.</summary>
public interface IDiscordPresenceStatus
{
    DiscordPresenceStatusDto Current { get; }

    void Set(string state);
}
