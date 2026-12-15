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

using System.Globalization;
using System.Text.RegularExpressions;

namespace NomNomzBot.Infrastructure.Music;

/// <summary>
/// Reads the optional play range a viewer adds to a song request, as in <c>!sr &lt;link&gt; 1:20-3:05</c>.
/// The range is the last word of the argument: <c>m:ss-m:ss</c>, <c>h:mm:ss-h:mm:ss</c>, plain seconds
/// (<c>80-200</c>), or an open end (<c>1:20-</c>). A link that carries <c>t=80</c> is never a range.
/// </summary>
internal static partial class SongRequestRange
{
    [GeneratedRegex(@"^(?<start>\d+(?::\d{1,2}){0,2})-(?<end>\d+(?::\d{1,2}){0,2})?$")]
    private static partial Regex RangeToken();

    public static (string Query, TimeSpan? Start, TimeSpan? End) Split(string argument)
    {
        string trimmed = argument.TrimEnd();
        int lastSpace = trimmed.LastIndexOfAny([' ', '\t']);
        if (lastSpace < 0)
            return (argument, null, null);

        Match match = RangeToken().Match(trimmed[(lastSpace + 1)..]);
        if (!match.Success)
            return (argument, null, null);

        TimeSpan? start = ParseTime(match.Groups["start"].Value);
        TimeSpan? end = match.Groups["end"].Success ? ParseTime(match.Groups["end"].Value) : null;
        if (start is null || (match.Groups["end"].Success && end is null))
            return (argument, null, null);

        return (trimmed[..lastSpace].TrimEnd(), start, end);
    }

    public static TimeSpan? Clamp(
        TimeSpan? start,
        TimeSpan? end,
        TimeSpan trackLength,
        TimeSpan cap
    )
    {
        TimeSpan from = start ?? TimeSpan.Zero;
        TimeSpan to = end is { } e && e < trackLength ? e : trackLength;
        if (to <= from)
            return null;

        TimeSpan length = to - from;
        return length < cap ? length : cap;
    }

    private static TimeSpan? ParseTime(string text)
    {
        string[] parts = text.Split(':');
        double seconds = 0;
        foreach (string part in parts)
            seconds = (seconds * 60) + double.Parse(part, CultureInfo.InvariantCulture);

        return TimeSpan.FromSeconds(seconds);
    }
}
