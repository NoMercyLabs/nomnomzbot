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

using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Music.Services;

namespace NomNomzBot.Infrastructure.Commands.FeatureAreas;

/// <summary>The shared "a music provider is connected" question both music areas ask.</summary>
internal static class MusicProviderProbe
{
    public static async Task<FeatureAreaStatus> ConnectedAsync(
        IMusicService music,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        string? provider = await music.GetActiveProviderKeyAsync(broadcasterId.ToString(), ct);
        return provider switch
        {
            null => FeatureAreaStatus.Inactive("No music provider is connected."),
            _ => FeatureAreaStatus.Active,
        };
    }
}
