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

using System.Net;
using System.Text.Json;
using NomNomzBot.Application.Contracts.Twitch.WebApi;

namespace NomNomzBot.Infrastructure.Twitch.WebApi;

/// <summary>Names why a web-API call failed, from its HTTP status or the GraphQL errors in its answer.</summary>
public static class TwitchWebFailureReason
{
    public static string FromStatus(HttpStatusCode status) =>
        status switch
        {
            HttpStatusCode.Unauthorized => TwitchWebBrokenReasons.SignInEnded,
            HttpStatusCode.Forbidden => TwitchWebBrokenReasons.Refused,
            _ => TwitchWebBrokenReasons.Network,
        };

    /// <summary>The reason for a non-empty GraphQL <c>errors</c> list, read from each error's message.</summary>
    public static string FromErrors(JsonElement errors)
    {
        string messages = string.Join(' ', errors.EnumerateArray().Select(MessageOf))
            .ToLowerInvariant();

        if (messages.Contains("integrity", StringComparison.Ordinal))
            return TwitchWebBrokenReasons.BrowserCheck;

        if (
            messages.Contains("unauthorized", StringComparison.Ordinal)
            || messages.Contains("unauthenticated", StringComparison.Ordinal)
        )
            return TwitchWebBrokenReasons.SignInEnded;

        return TwitchWebBrokenReasons.Refused;
    }

    private static string MessageOf(JsonElement error)
    {
        if (
            error.ValueKind != JsonValueKind.Object
            || !error.TryGetProperty("message", out JsonElement message)
            || message.ValueKind != JsonValueKind.String
        )
            return string.Empty;

        return message.GetString() ?? string.Empty;
    }
}
