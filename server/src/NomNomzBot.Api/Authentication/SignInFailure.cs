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

namespace NomNomzBot.Api.Authentication;

/// <summary>The reasons the login page can name when a web sign-in did not work, and where each comes from.</summary>
public static class SignInFailure
{
    public const string Refused = "refused";
    public const string Blocked = "blocked";
    public const string Expired = "expired";
    public const string NotSetUp = "not_set_up";
    public const string Failed = "failed";
    public const string TwoAccounts = "two_accounts";

    /// <summary>The reason a sign-in could not start.</summary>
    public static string AtStart(string? errorCode) =>
        errorCode switch
        {
            "TWITCH_NOT_CONFIGURED" or "SERVICE_UNAVAILABLE" => NotSetUp,
            _ => Failed,
        };

    /// <summary>
    /// The reason a sign-in could not finish. SERVICE_UNAVAILABLE is a fault here, not a missing setup: the
    /// platform had its app when the sign-in started.
    /// </summary>
    public static string AtCallback(string? errorCode) =>
        errorCode switch
        {
            "NETWORK_BLOCKED" => Blocked,
            "TWITCH_NOT_CONFIGURED" => NotSetUp,
            "TWO_ACCOUNTS" => TwoAccounts,
            _ => Failed,
        };

    /// <summary>The reason behind the <c>error</c> a platform sends back instead of a code.</summary>
    public static string FromPlatform(string? error) =>
        error switch
        {
            "access_denied" => Refused,
            _ => Failed,
        };
}
