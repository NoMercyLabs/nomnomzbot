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

using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Application.Contracts.Twitch;

/// <summary>
/// The facts of a <c>missing_scope</c> refusal that the signed-in person can solve: their own Twitch grant lacks
/// <paramref name="OwnPermission"/>. A gap in the channel's grant has the same code without these facts.
/// </summary>
public sealed record OwnPermissionNeeded(string OwnPermission) : IResponseErrorData
{
    public static Result<T> Refuse<T>(string scope) =>
        Result.Failure<T>(
            $"Missing required scope '{scope}'.",
            TwitchErrorCodes.MissingScope,
            errorData: new OwnPermissionNeeded(scope)
        );
}
