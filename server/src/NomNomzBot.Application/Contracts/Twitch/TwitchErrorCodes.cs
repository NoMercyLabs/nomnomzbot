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

namespace NomNomzBot.Application.Contracts.Twitch;

/// <summary>
/// The closed set of <c>Result.ErrorCode</c> values Helix calls fail with (twitch-helix.md §3). Controllers
/// translate these to problem-details status codes (<c>missing_scope</c>→403, <c>no_token</c>→409,
/// <c>rate_limited</c>→429, <c>not_found</c>→404, others→502/500). One source of truth — no string literals.
/// </summary>
public static class TwitchErrorCodes
{
    public const string NoToken = "no_token";
    public const string MissingScope = "missing_scope";
    public const string Unauthorized = "unauthorized";

    /// <summary>Twitch answered 403: the token is valid, but Twitch refuses this action here.</summary>
    public const string Forbidden = "forbidden";
    public const string RateLimited = "rate_limited";
    public const string NotFound = "not_found";
    public const string Conflict = "conflict";
    public const string TwitchError = "twitch_error";
    public const string Transport = "transport";

    /// <summary>A chat message Twitch accepted but AutoMod holds for review (Send Chat Message drop_reason).</summary>
    public const string AutoModHeld = "automod_held";

    /// <summary>Our own text filter refused the text before Twitch saw it.</summary>
    public const string TextFlagged = "TEXT_FLAGGED";
}
