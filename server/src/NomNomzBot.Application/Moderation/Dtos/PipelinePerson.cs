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

namespace NomNomzBot.Application.Moderation.Dtos;

/// <summary>A viewer a pipeline step acts on, found on the channel's own platform.</summary>
/// <param name="UserId">The viewer's id on <paramref name="Provider"/>.</param>
/// <param name="DisplayName">The name a reply uses.</param>
/// <param name="Provider">The channel's own platform.</param>
public sealed record PipelinePerson(string UserId, string DisplayName, string Provider)
{
    /// <summary>The login on Twitch; null for a viewer who was not looked up there.</summary>
    public string? Login { get; init; }
}
