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
using System.Net;
using NomNomzBot.Application.CustomEvents.Services;
using NomNomzBot.Infrastructure.Sandbox;

namespace NomNomzBot.Infrastructure.CustomEvents;

/// <summary>
/// The reasons a feed check can fail: the text the bot stores, and the kind it tells the feed page. An exception's
/// own text can hold the full address with a token in it, so it is never stored or sent.
/// </summary>
internal static class CustomDataFeedFailure
{
    public const string NoAddress = "The feed has no usable address.";
    public const string Refused = "The connection was refused.";
    public const string Dropped = "The connection dropped.";
    public const string Unreadable = "A message could not be read.";
    public const string SecretUnreadable = "The saved secret could not be read.";
    public const string DataTooLarge = "The data is larger than 64 KB, so it was refused.";
    private const string Unreachable = "The address could not be reached.";
    private const string TimedOut = "The address did not answer in time.";
    private const string Unknown = "The check failed.";
    private const string StatusStart = "HTTP ";
    private const string StatusEnd = " from the endpoint.";
    private const string TooLargeStart = "Response body exceeded the ";

    public static string FromStatus(HttpStatusCode status) =>
        $"{StatusStart}{(int)status}{StatusEnd}";

    public static string TooLarge(int maxBytes) => $"{TooLargeStart}{maxBytes} byte cap.";

    public static string FromException(Exception fault) =>
        fault switch
        {
            OperationCanceledException or TimeoutException => TimedOut,
            HttpRequestException or IOException => Unreachable,
            _ => Unknown,
        };

    /// <summary>What the feed page may know about a stored error; a text from elsewhere is only "other".</summary>
    public static CustomDataSourceErrorDto? Describe(string? stored) =>
        stored switch
        {
            null or "" => null,
            NoAddress => new("no_address"),
            Unreachable => new("unreachable"),
            TimedOut => new("timeout"),
            Refused => new("refused"),
            Dropped => new("dropped"),
            Unreadable => new("unreadable"),
            SecretUnreadable => new("secret_unreadable"),
            DataTooLarge => new("too_large"),
            _ when StatusOf(stored) is { } status => new("http_status", status),
            _ when stored.StartsWith(TooLargeStart, StringComparison.Ordinal) => new("too_large"),
            _ when stored.EndsWith(EgressHostAllowlist.RefusalEnd, StringComparison.Ordinal) => new(
                "not_allowed"
            ),
            _ => new("other"),
        };

    private static int? StatusOf(string stored)
    {
        if (
            !stored.StartsWith(StatusStart, StringComparison.Ordinal)
            || !stored.EndsWith(StatusEnd, StringComparison.Ordinal)
            || stored.Length <= StatusStart.Length + StatusEnd.Length
        )
            return null;

        bool isNumber = int.TryParse(
            stored.AsSpan()[StatusStart.Length..^StatusEnd.Length],
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out int status
        );
        return isNumber ? status : null;
    }
}
