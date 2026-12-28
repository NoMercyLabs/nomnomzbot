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

using NomNomzBot.Application.Widgets.Services;

namespace NomNomzBot.Api.Hubs;

/// <summary>Sends <see cref="IOverlaySettingsNotifier"/> settings over the <see cref="IWidgetNotifier"/> hub.</summary>
internal sealed class OverlaySettingsNotifierAdapter(IWidgetNotifier notifier)
    : IOverlaySettingsNotifier
{
    public Task SendSettingsAsync(
        Guid broadcasterId,
        Guid widgetId,
        Dictionary<string, object> settings,
        CancellationToken ct = default
    ) =>
        notifier.SendSettingsChangedAsync(
            broadcasterId.ToString(),
            widgetId.ToString(),
            new(widgetId.ToString(), settings),
            ct
        );
}
