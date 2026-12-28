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
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Application.Widgets.Dtos;

namespace NomNomzBot.Application.Widgets.Services;

/// <summary>Saves a channel-wide overlay choice and lets the open overlays follow at once.</summary>
public interface IOverlayLookService
{
    Task<Result<ChannelAudioMixDto>> SetAudioMixAsync(
        Guid broadcasterId,
        UpdateChannelAudioMixRequest request,
        CancellationToken ct = default
    );

    Task<Result<OverlayThemeColor>> SetThemeColorAsync(
        Guid broadcasterId,
        UpdateOverlayThemeColorRequest request,
        CancellationToken ct = default
    );
}
