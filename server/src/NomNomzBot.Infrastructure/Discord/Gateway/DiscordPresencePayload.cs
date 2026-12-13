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

using System.Text.Json;
using System.Text.RegularExpressions;
using NomNomzBot.Application.Contracts.Discord;

namespace NomNomzBot.Infrastructure.Discord.Gateway;

/// <summary>
/// Reads the documented Discord <c>PRESENCE_UPDATE</c> gateway payload (the <c>d</c> object) into a
/// <see cref="DiscordPresenceUpdate"/>. A Streaming activity (type 1) whose url is on twitch.tv is the purple
/// status; Discord sets it only for a member who linked Twitch.
/// </summary>
public static partial class DiscordPresencePayload
{
    private const int StreamingActivityType = 1;

    [GeneratedRegex(
        @"^https?://(?:www\.|go\.)?twitch\.tv/(?<login>[A-Za-z0-9_]{1,25})/?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250
    )]
    private static partial Regex TwitchUrl();

    public static DiscordPresenceUpdate? Parse(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        string? guildId = ReadString(root, "guild_id");
        if (
            guildId is null
            || !root.TryGetProperty("user", out JsonElement user)
            || ReadString(user, "id") is not { } userId
        )
            return null;

        if (
            root.TryGetProperty("activities", out JsonElement activities)
            && activities.ValueKind == JsonValueKind.Array
        )
        {
            foreach (JsonElement activity in activities.EnumerateArray())
            {
                DiscordPresenceUpdate? streaming = ReadStreaming(activity, guildId, userId, user);
                if (streaming is not null)
                    return streaming;
            }
        }

        return new(guildId, userId, ReadString(user, "username"), null, null, null, null, null);
    }

    /// <summary>The Twitch login of a twitch.tv stream url, or null when the url is not one.</summary>
    public static string? TwitchLoginFromUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;

        Match match = TwitchUrl().Match(url.Trim());
        return match.Success ? match.Groups["login"].Value.ToLowerInvariant() : null;
    }

    private static DiscordPresenceUpdate? ReadStreaming(
        JsonElement activity,
        string guildId,
        string userId,
        JsonElement user
    )
    {
        if (
            !activity.TryGetProperty("type", out JsonElement type)
            || type.ValueKind != JsonValueKind.Number
            || type.GetInt32() != StreamingActivityType
        )
            return null;

        string? url = ReadString(activity, "url");
        string? login = TwitchLoginFromUrl(url);
        if (login is null)
            return null;

        bool hasCreated =
            activity.TryGetProperty("created_at", out JsonElement created)
            && created.ValueKind == JsonValueKind.Number;
        DateTimeOffset? startedAt = hasCreated switch
        {
            true => DateTimeOffset.FromUnixTimeMilliseconds(created.GetInt64()),
            false => null,
        };

        return new(
            guildId,
            userId,
            ReadString(user, "username"),
            login,
            url,
            ReadString(activity, "details"),
            ReadString(activity, "state"),
            startedAt
        );
    }

    private static string? ReadString(JsonElement element, string name)
    {
        bool found =
            element.TryGetProperty(name, out JsonElement value)
            && value.ValueKind == JsonValueKind.String;
        return found switch
        {
            true => value.GetString(),
            false => null,
        };
    }
}
