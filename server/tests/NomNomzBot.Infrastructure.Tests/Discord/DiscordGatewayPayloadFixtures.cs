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

namespace NomNomzBot.Infrastructure.Tests.Discord;

/// <summary>
/// The one shared home of Discord gateway example payloads. They follow the PRESENCE_UPDATE event and the
/// Activity structure (type 1 = Streaming, url, details, state, created_at in unix milliseconds) in the Discord
/// developer docs, Gateway Events and Activity Object pages. Only ids and names are made up.
/// </summary>
internal static class DiscordGatewayPayloadFixtures
{
    public const string GuildId = "290926798999357250";
    public const string MemberId = "80351110224678912";
    public const long StreamStartedAtMs = 1_786_000_000_000;

    public static string PresenceStreamingOnTwitch(
        string login = "coolstreamer",
        long createdAtMs = StreamStartedAtMs,
        string userId = MemberId
    ) =>
        $$"""
            {
              "user": { "id": "{{userId}}", "username": "CoolStreamer" },
              "guild_id": "{{GuildId}}",
              "status": "online",
              "client_status": { "desktop": "online" },
              "activities": [
                {
                  "name": "Twitch",
                  "type": 1,
                  "url": "https://www.twitch.tv/{{login}}",
                  "created_at": {{createdAtMs}},
                  "details": "Building a bot",
                  "state": "Software and Game Development"
                }
              ]
            }
            """;

    public static string PresenceStreamingOnYouTube() =>
        $$"""
            {
              "user": { "id": "{{MemberId}}", "username": "CoolStreamer" },
              "guild_id": "{{GuildId}}",
              "status": "online",
              "activities": [
                {
                  "name": "YouTube",
                  "type": 1,
                  "url": "https://www.youtube.com/watch?v=abc123",
                  "created_at": {{StreamStartedAtMs}},
                  "details": "Building a bot"
                }
              ]
            }
            """;

    public static string PresencePlayingAGame(string userId = MemberId) =>
        $$"""
            {
              "user": { "id": "{{userId}}", "username": "CoolStreamer" },
              "guild_id": "{{GuildId}}",
              "status": "online",
              "activities": [
                { "name": "Some Game", "type": 0, "created_at": {{StreamStartedAtMs}} }
              ]
            }
            """;
}
