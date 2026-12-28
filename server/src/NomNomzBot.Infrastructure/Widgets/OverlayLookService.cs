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
using NomNomzBot.Application.Widgets.Services;

namespace NomNomzBot.Infrastructure.Widgets;

public sealed class OverlayLookService(
    IChannelAudioMixService audioMix,
    IOverlayThemeColorService themeColor,
    IWidgetService widgets,
    IOverlaySettingsNotifier overlays
) : IOverlayLookService
{
    public async Task<Result<ChannelAudioMixDto>> SetAudioMixAsync(
        Guid broadcasterId,
        UpdateChannelAudioMixRequest request,
        CancellationToken ct = default
    )
    {
        Result<ChannelAudioMixDto> saved = await audioMix.UpdateAsync(broadcasterId, request, ct);
        if (saved.IsFailure)
            return saved;

        // Straight to the open pages, not as a saved widget setting: that would also resize the sources in OBS.
        await PushAsync(
            broadcasterId,
            await widgets.GetChannelVolumeWidgetSettingsAsync(broadcasterId, ct),
            ct
        );
        return saved;
    }

    public async Task<Result<OverlayThemeColor>> SetThemeColorAsync(
        Guid broadcasterId,
        UpdateOverlayThemeColorRequest request,
        CancellationToken ct = default
    )
    {
        Result<OverlayThemeColor> saved = await themeColor.SetAsync(broadcasterId, request, ct);
        if (saved.IsFailure)
            return saved;

        await PushAsync(
            broadcasterId,
            await widgets.GetChannelColorWidgetSettingsAsync(broadcasterId, ct),
            ct
        );
        return saved;
    }

    private async Task PushAsync(
        Guid broadcasterId,
        IReadOnlyDictionary<Guid, Dictionary<string, object>> open,
        CancellationToken ct
    )
    {
        foreach ((Guid widgetId, Dictionary<string, object> settings) in open)
            await overlays.SendSettingsAsync(broadcasterId, widgetId, settings, ct);
    }
}
