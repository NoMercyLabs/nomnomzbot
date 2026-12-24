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

namespace NomNomzBot.Application.Raids;

/// <summary>Finds the Twitch channels that are live now and match a name, for the target of a raid.</summary>
public interface ILiveChannelSearch
{
    /// <summary>The matches, best name match first and then most watched first.</summary>
    Task<Result<IReadOnlyList<LiveChannel>>> FindAsync(
        string query,
        CancellationToken cancellationToken = default
    );
}

/// <summary>One live channel. <c>ViewerCount</c> is null when Twitch did not say how many watch.</summary>
public sealed record LiveChannel(
    string Id,
    string DisplayName,
    string Login,
    string? ThumbnailUrl,
    string? GameName,
    int? ViewerCount
);
