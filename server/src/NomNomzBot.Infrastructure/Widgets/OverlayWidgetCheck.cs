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
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;

namespace NomNomzBot.Infrastructure.Widgets;

/// <summary>Where a channel's overlay-only widget stands. Each caller words its own reply for each state.</summary>
public enum OverlayWidgetStatus
{
    /// <summary>The channel never added the widget.</summary>
    NotInstalled,

    /// <summary>The channel added the widget and turned it off.</summary>
    Disabled,

    /// <summary>The widget is on, but no browser source has it open, so nobody would see an event.</summary>
    NotAttached,

    /// <summary>The widget is on and a browser source has it open.</summary>
    Open,
}

/// <summary>The state of the widget, and the widget itself when the channel has it.</summary>
public sealed record OverlayWidgetCheck(OverlayWidgetStatus Status, WidgetDetail? Widget);

/// <summary>
/// The one check an action makes before it sends an event to a widget that only shows on stream: the channel
/// installed it, it is on, and a browser source has it open. Dispatching an event succeeds whether or not any
/// browser source is open, so the caller must know and say so.
/// </summary>
public static class OverlayWidgetCheckExtensions
{
    public static async Task<OverlayWidgetCheck> CheckOverlayAsync(
        this IWidgetService widgets,
        Guid broadcasterId,
        string widgetKey,
        CancellationToken ct
    )
    {
        Result<WidgetDetail> found = await widgets.FindInstalledAsync(
            broadcasterId.ToString(),
            widgetKey,
            ct
        );

        return found switch
        {
            { IsSuccess: false } => new(OverlayWidgetStatus.NotInstalled, null),
            { Value.IsEnabled: false } => new(OverlayWidgetStatus.Disabled, found.Value),
            { Value.IsAttached: false } => new(OverlayWidgetStatus.NotAttached, found.Value),
            _ => new(OverlayWidgetStatus.Open, found.Value),
        };
    }
}
