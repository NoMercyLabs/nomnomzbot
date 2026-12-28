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

namespace NomNomzBot.Application.Widgets.Services;

/// <summary>Hands new settings to an overlay that is open now, without saving them on the widget.</summary>
public interface IOverlaySettingsNotifier
{
    Task SendSettingsAsync(
        Guid broadcasterId,
        Guid widgetId,
        Dictionary<string, object> settings,
        CancellationToken ct = default
    );
}
