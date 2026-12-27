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

namespace NomNomzBot.Application.Identity.Dtos;

/// <summary>Who just signed in and where they can go, so the dashboard picks their first page.</summary>
/// <param name="Known">True for an owner, a helper of a channel, or a person who answered before.</param>
/// <param name="Intent">The stored answer: <c>stream</c>, <c>moderate</c> or <c>watch</c>; null when never asked.</param>
/// <param name="Platform">The platform of the newest sign-in.</param>
/// <param name="Login">The name used in addresses.</param>
/// <param name="DisplayName">The name shown on screen.</param>
/// <param name="OwnChannelId">The person's own channel, or null when they have none.</param>
/// <param name="Channels">The person's own channels first, then the channels they help on.</param>
public sealed record ArrivalDto(
    bool Known,
    string? Intent,
    string Platform,
    string Login,
    string DisplayName,
    Guid? OwnChannelId,
    IReadOnlyList<ArrivalChannelDto> Channels
);

/// <summary>One channel a person can work on after signing in.</summary>
/// <param name="Id">The channel id.</param>
/// <param name="Login">The channel's name in addresses.</param>
/// <param name="Name">The channel's display name.</param>
/// <param name="Platform">The platform the channel is on.</param>
/// <param name="Role">The person's role there, in lower case; permit when they hold only single permits.</param>
public sealed record ArrivalChannelDto(
    Guid Id,
    string Login,
    string Name,
    string Platform,
    string Role
);

/// <summary>The answer of a new person: <c>stream</c>, <c>moderate</c> or <c>watch</c>.</summary>
public sealed record SetArrivalIntentRequest(string Intent);
