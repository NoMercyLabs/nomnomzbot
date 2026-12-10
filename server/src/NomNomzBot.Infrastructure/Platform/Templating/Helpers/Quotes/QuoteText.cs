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
using NomNomzBot.Application.Quotes.Dtos;

namespace NomNomzBot.Infrastructure.Platform.Templating.Helpers.Quotes;

/// <summary>How a quote prints: the numbered line, the credit and the channel-local day.</summary>
internal static class QuoteText
{
    /// <summary><c>#12 "that was close"</c>.</summary>
    public static string Line(QuoteDto quote) => $"#{quote.Number} \"{quote.Text}\"";

    /// <summary><c>#12 "that was close" (ViewerTwo, 2026-03-01)</c>; only the credit parts the quote has.</summary>
    public static string LineWithCredit(QuoteDto quote, string? timezone)
    {
        List<string> credit = [];
        if (!string.IsNullOrWhiteSpace(quote.QuotedDisplayName))
            credit.Add(quote.QuotedDisplayName);
        string date = Date(quote, timezone);
        if (date.Length > 0)
            credit.Add(date);

        return credit.Count == 0 ? Line(quote) : $"{Line(quote)} ({string.Join(", ", credit)})";
    }

    /// <summary>The day the quote was said in the channel's zone (UTC when it has none); empty without a date.</summary>
    public static string Date(QuoteDto quote, string? timezone)
    {
        if (quote.QuotedAt is not { } quotedAt)
            return string.Empty;

        DateTimeOffset utc = new(DateTime.SpecifyKind(quotedAt, DateTimeKind.Utc));
        return TimeZoneInfo
            .ConvertTime(utc, TimeZoneOf(timezone))
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static TimeZoneInfo TimeZoneOf(string? timezone)
    {
        if (string.IsNullOrWhiteSpace(timezone))
            return TimeZoneInfo.Utc;

        return TimeZoneInfo.TryFindSystemTimeZoneById(timezone, out TimeZoneInfo? zone) switch
        {
            true => zone,
            false => TimeZoneInfo.Utc,
        };
    }
}
