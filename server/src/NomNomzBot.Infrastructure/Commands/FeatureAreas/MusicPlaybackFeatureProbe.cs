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

/// <summary>A music provider is connected for the channel.</summary>
public sealed class MusicPlaybackFeatureProbe(IMusicService music) : IFeatureAreaProbe
{
    public string Area => BuiltinFeatureAreas.MusicPlayback;

    public Task<FeatureAreaStatus> ProbeAsync(
        Guid broadcasterId,
        string builtinKey,
        CancellationToken ct = default
    ) => MusicProviderProbe.ConnectedAsync(music, broadcasterId, ct);
}
