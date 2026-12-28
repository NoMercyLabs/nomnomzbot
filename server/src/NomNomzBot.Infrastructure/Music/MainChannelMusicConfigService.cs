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

using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Music;

/// <summary>One set of music settings per streamer: a linked channel reads and saves those of the main channel.</summary>
public sealed class MainChannelMusicConfigService(
    [FromKeyedServices(BroadcastPipelineGuard.Unguarded)] IMusicConfigService inner,
    MainChannel mainChannel
) : IMusicConfigService
{
    public Task<Result<MusicConfigDto>> GetConfigAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    ) =>
        mainChannel.RunAsync(
            broadcasterId,
            main => inner.GetConfigAsync(main, cancellationToken),
            cancellationToken
        );

    public Task<bool> IsYouTubeSwitchedOffAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    ) =>
        mainChannel.RunAsync(
            broadcasterId,
            main => inner.IsYouTubeSwitchedOffAsync(main, cancellationToken),
            cancellationToken
        );

    public MusicConfigDto GetDefaults() => inner.GetDefaults();

    public Task<Result<MusicConfigDto>> UpdateConfigAsync(
        string broadcasterId,
        UpdateMusicConfigDto request,
        CancellationToken cancellationToken = default
    ) =>
        mainChannel.RunAsync(
            broadcasterId,
            main => inner.UpdateConfigAsync(main, request, cancellationToken),
            cancellationToken
        );
}
