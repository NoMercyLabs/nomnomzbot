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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;

namespace NomNomzBot.Infrastructure.Commands.FeatureAreas;

/// <summary>Song requests are on in the music config AND a music provider is connected. A closed queue is still active.</summary>
public sealed class SongRequestsFeatureProbe(IMusicConfigService config, IMusicService music)
    : IFeatureAreaProbe
{
    public string Area => BuiltinFeatureAreas.SongRequests;

    public async Task<FeatureAreaStatus> ProbeAsync(
        Guid broadcasterId,
        string builtinKey,
        CancellationToken ct = default
    )
    {
        Result<MusicConfigDto> result = await config.GetConfigAsync(broadcasterId.ToString(), ct);
        if (result is { IsSuccess: true, Value.IsEnabled: false })
            return FeatureAreaStatus.Inactive("Song requests are turned off.");

        return await MusicProviderProbe.ConnectedAsync(music, broadcasterId, ct);
    }
}
