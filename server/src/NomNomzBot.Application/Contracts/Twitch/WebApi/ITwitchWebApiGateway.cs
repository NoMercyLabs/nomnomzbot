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

using System.Text.Json;
using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Application.Contracts.Twitch.WebApi;

/// <summary>
/// The only code that calls Twitch's own web API (gql.twitch.tv). It runs one catalogue operation with the
/// owner's saved web session token, checks the answer's shape, and records the capability's health. It
/// never throws for a Twitch or network failure and never puts the token in a result, log or event.
/// </summary>
public interface ITwitchWebApiGateway
{
    /// <summary>
    /// Runs <paramref name="operation"/> for the owner of <paramref name="broadcasterId"/>. The gateway adds the
    /// channel's Twitch id as <c>channelID</c>; <paramref name="variables"/> holds the rest.
    /// </summary>
    Task<Result<JsonElement>> CallAsync(
        Guid broadcasterId,
        TwitchWebOperation operation,
        IReadOnlyDictionary<string, string> variables,
        CancellationToken cancellationToken = default
    );

    /// <summary>Runs the read-only probe of <paramref name="capability"/>, which records its health.</summary>
    Task<Result> ProbeAsync(
        Guid broadcasterId,
        string capability,
        CancellationToken cancellationToken = default
    );
}
