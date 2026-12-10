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

using NomNomzBot.Domain.Chat.ValueObjects;

namespace NomNomzBot.Infrastructure.Chat;

/// <summary>
/// The role badges of the platforms that publish no badge art (YouTube, Kick). Each role is its own badge set,
/// so a YouTube or Kick line never wears Twitch art, and each icon is a built-in SVG data url.
/// Icon glyphs are Lucide (ISC license).
/// </summary>
public static class PlatformChatBadges
{
    public const string YouTubeOwner = "youtube_owner";
    public const string YouTubeModerator = "youtube_moderator";
    public const string YouTubeMember = "youtube_member";
    public const string YouTubeVerified = "youtube_verified";

    public const string KickBroadcaster = "kick_broadcaster";
    public const string KickModerator = "kick_moderator";
    public const string KickSubscriber = "kick_subscriber";

    private const string KickPrefix = "kick_";
    private const string Version = "1";

    private const string Play = "M6 3 20 12 6 21 6 3z";
    private const string Wrench =
        "M14.7 6.3a1 1 0 0 0 0 1.4l1.6 1.6a1 1 0 0 0 1.4 0l3.77-3.77a6 6 0 0 1-7.94 7.94l-6.91 6.91a2.12 2.12 0 0 1-3-3l6.91-6.91a6 6 0 0 1 7.94-7.94l-3.76 3.76z";
    private const string Star =
        "M11.525 2.295a.53.53 0 0 1 .95 0l2.31 4.679a2.123 2.123 0 0 0 1.595 1.16l5.166.756a.53.53 0 0 1 .294.904l-3.736 3.638a2.123 2.123 0 0 0-.611 1.878l.882 5.14a.53.53 0 0 1-.771.56l-4.618-2.428a2.122 2.122 0 0 0-1.973 0L6.396 21.01a.53.53 0 0 1-.77-.56l.881-5.139a2.122 2.122 0 0 0-.611-1.879L2.16 9.795a.53.53 0 0 1 .294-.906l5.165-.755a2.122 2.122 0 0 0 1.597-1.16z";
    private const string Check = "M20 6 9 17l-5-5";
    private const string Gem = "M6 3h12l4 6-10 13L2 9Z";
    private const string Shield =
        "M20 13c0 5-3.5 7.5-7.66 8.95a1 1 0 0 1-.67-.01C7.5 20.5 4 18 4 13V6a1 1 0 0 1 1-1c2 0 4.5-1.2 6.24-2.72a1.17 1.17 0 0 1 1.52 0C14.51 3.81 17 5 19 5a1 1 0 0 1 1 1z";
    private const string Crown =
        "M11.562 3.266a.5.5 0 0 1 .876 0L15.39 8.87a1 1 0 0 0 1.516.294L21.183 5.5a.5.5 0 0 1 .798.519l-2.834 10.246a1 1 0 0 1-.956.734H5.81a1 1 0 0 1-.957-.734L2.02 6.02a.5.5 0 0 1 .798-.519l4.276 3.664a1 1 0 0 0 1.516-.294zM5 21h14";
    private const string Flag = "M4 15s1-1 4-1 5 2 8 2 4-1 4-1V3s-1 1-4 1-5-2-8-2-4 1-4 1zM4 22v-7";
    private const string Gift =
        "M20 12v10H4V12M2 7h20v5H2zM12 22V7M12 7H7.5a2.5 2.5 0 0 1 0-5C11 2 12 7 12 7zM12 7h4.5a2.5 2.5 0 0 0 0-5C13 2 12 7 12 7z";

    private const string YouTubeRed = "#FF0000";
    private const string YouTubeBlue = "#5E84F1";
    private const string YouTubeGreen = "#2BA640";
    private const string Grey = "#717171";
    private const string KickGreen = "#53FC18";
    private const string Ink = "#0B0E0F";
    private const string White = "#FFFFFF";

    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Icons =
        new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            [YouTubeOwner] = Icon(YouTubeRed, White, Play, filled: true),
            [YouTubeModerator] = Icon(YouTubeBlue, White, Wrench, filled: false),
            [YouTubeMember] = Icon(YouTubeGreen, White, Star, filled: true),
            [YouTubeVerified] = Icon(Grey, White, Check, filled: false),
            [KickBroadcaster] = Icon(KickGreen, Ink, Play, filled: true),
            [KickModerator] = Icon(KickGreen, Ink, Wrench, filled: false),
            [KickSubscriber] = Icon(KickGreen, Ink, Star, filled: true),
            [KickPrefix + "vip"] = Icon(KickGreen, Ink, Gem, filled: true),
            [KickPrefix + "verified"] = Icon(KickGreen, Ink, Check, filled: false),
            [KickPrefix + "staff"] = Icon(KickGreen, Ink, Shield, filled: true),
            [KickPrefix + "og"] = Icon(KickGreen, Ink, Crown, filled: false),
            [KickPrefix + "founder"] = Icon(KickGreen, Ink, Flag, filled: false),
            [KickPrefix + "sub_gifter"] = Icon(KickGreen, Ink, Gift, filled: false),
        };

    /// <summary>True when the badge belongs to a platform set here, so Twitch art is never looked up for it.</summary>
    public static bool IsPlatformBadge(ChatBadge badge) =>
        badge.SetId.StartsWith("youtube_", StringComparison.Ordinal)
        || badge.SetId.StartsWith(KickPrefix, StringComparison.Ordinal);

    /// <summary>The icon urls by size ("1", "2", "4"); empty for a platform badge with no icon.</summary>
    public static IReadOnlyDictionary<string, string> UrlsFor(ChatBadge badge) =>
        Icons.TryGetValue(badge.SetId, out IReadOnlyDictionary<string, string>? urls) switch
        {
            true => urls,
            false => new Dictionary<string, string>(),
        };

    /// <summary>A YouTube author's roles, in the order YouTube shows them.</summary>
    public static IReadOnlyList<ChatBadge> ForYouTube(
        bool isOwner,
        bool isModerator,
        bool isMember,
        bool isVerified
    )
    {
        List<ChatBadge> badges = new(4);
        if (isOwner)
            badges.Add(new(YouTubeOwner, Version));
        if (isModerator)
            badges.Add(new(YouTubeModerator, Version));
        if (isMember)
            badges.Add(new(YouTubeMember, Version));
        if (isVerified)
            badges.Add(new(YouTubeVerified, Version));
        return badges;
    }

    /// <summary>A Kick sender's identity badges; the count (subscribed months) rides along as the info.</summary>
    public static IReadOnlyList<ChatBadge> ForKick(IEnumerable<(string Type, int? Count)> badges) =>
        [
            .. badges.Select(b => new ChatBadge(
                KickPrefix + b.Type.ToLowerInvariant(),
                Version,
                b.Count?.ToString(System.Globalization.CultureInfo.InvariantCulture)
            )),
        ];

    private static IReadOnlyDictionary<string, string> Icon(
        string background,
        string glyph,
        string path,
        bool filled
    )
    {
        string paint = filled switch
        {
            true => $"fill=\"{glyph}\" stroke=\"none\"",
            false =>
                $"fill=\"none\" stroke=\"{glyph}\" stroke-width=\"2.4\" stroke-linecap=\"round\" stroke-linejoin=\"round\"",
        };
        string svg =
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 18 18\">"
            + $"<rect width=\"18\" height=\"18\" rx=\"4\" fill=\"{background}\"/>"
            + $"<g transform=\"translate(3 3) scale(0.5)\" {paint}><path d=\"{path}\"/></g></svg>";
        string url = "data:image/svg+xml," + Uri.EscapeDataString(svg);
        return new Dictionary<string, string>
        {
            ["1"] = url,
            ["2"] = url,
            ["4"] = url,
        };
    }
}
