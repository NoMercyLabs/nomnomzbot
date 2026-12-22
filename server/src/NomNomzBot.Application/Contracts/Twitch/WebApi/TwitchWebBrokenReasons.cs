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

namespace NomNomzBot.Application.Contracts.Twitch.WebApi;

/// <summary>Why a web-API chat capability is broken.</summary>
public static class TwitchWebBrokenReasons
{
    /// <summary>Twitch answered, but refused the call.</summary>
    public const string Refused = "refused";

    /// <summary>The saved web session token no longer signs in; only a new token fixes it.</summary>
    public const string SignInEnded = "sign_in_ended";

    /// <summary>The answer is missing a field the catalogue expects: Twitch changed the call.</summary>
    public const string ShapeChanged = "shape_changed";

    /// <summary>Twitch guards the call with its browser check, which the bot never tries to get around.</summary>
    public const string BrowserCheck = "browser_check";

    /// <summary>The call did not reach Twitch or got no usable answer in time.</summary>
    public const string Network = "network";
}
