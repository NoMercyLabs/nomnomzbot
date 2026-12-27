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

namespace NomNomzBot.Infrastructure.Widgets;

/// <summary>
/// The text a <c>time</c>, <c>date</c>, <c>datetime</c> or <c>timezone</c> setting holds. An empty text means the
/// streamer chose nothing, and that is always allowed.
/// </summary>
internal static class WidgetSettingMoment
{
    /// <summary>What is wrong with the text for this kind of setting; null when it fits.</summary>
    public static string? Problem(string type, string text)
    {
        if (text.Length == 0)
            return null;

        return type switch
        {
            "time"
                when !TimeOnly.TryParseExact(
                    text,
                    "HH:mm",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out _
                ) => "must be a time like 20:30.",
            "date"
                when !DateOnly.TryParseExact(
                    text,
                    "yyyy-MM-dd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out _
                ) => "must be a date like 2026-12-31.",
            "datetime"
                when !DateTimeOffset.TryParse(
                    text,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out _
                ) => "must be a date and time like 2026-12-31T20:30:00Z.",
            "timezone" when !TimeZoneInfo.TryFindSystemTimeZoneById(text, out _) =>
                "must be a time zone like Europe/Amsterdam.",
            _ => null,
        };
    }
}
