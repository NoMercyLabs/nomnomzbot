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

using System.Text.RegularExpressions;

namespace NomNomzBot.Infrastructure.Stream.Clips;

/// <summary>Reads the id of a Twitch clip from its link.</summary>
internal static partial class TwitchClipLink
{
    /// <summary>The clip id in the link; null when the text holds no link to a clip.</summary>
    public static string? FindId(string text)
    {
        Match link = LinkPattern().Match(text);
        return link.Success ? link.Groups["id"].Value : null;
    }

    /// <summary>The clip id in a link, or the text itself when it is a bare id; else null.</summary>
    public static string? FindIdOrBareId(string text) =>
        FindId(text) ?? (BareIdPattern().IsMatch(text) ? text : null);

    // clips.twitch.tv/<id> · (m.|www.)twitch.tv/<channel>/clip/<id> · (m.|www.)twitch.tv/clip/<id>
    [GeneratedRegex(
        @"(?:clips\.twitch\.tv/|(?:m\.|www\.)?twitch\.tv/(?:\w+/)?clip/)(?<id>[A-Za-z0-9_-]+)",
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex LinkPattern();

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{1,100}\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex BareIdPattern();
}
