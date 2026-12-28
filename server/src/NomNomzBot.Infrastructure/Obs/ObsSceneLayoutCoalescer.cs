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

using Microsoft.Extensions.Logging;
using NomNomzBot.Domain.Obs.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Eventing;

namespace NomNomzBot.Infrastructure.Obs;

/// <summary>
/// Limits the <c>sceneLayout</c> messages a moving scene item sends: at most one per channel, scene and item in
/// every 100 ms window, leading and trailing. The first move goes out at once; the last move inside the window
/// goes out when the window ends. It is a singleton because the event handlers that feed it are scoped.
/// </summary>
public sealed class ObsSceneLayoutCoalescer
{
    private static readonly TimeSpan Window = TimeSpan.FromMilliseconds(100);

    private readonly IEventBus _eventBus;
    private readonly TimeProvider _time;
    private readonly DetachedWork _detached;
    private readonly ILogger<ObsSceneLayoutCoalescer> _logger;
    private readonly Lock _gate = new();
    private readonly Dictionary<(Guid Channel, string? Scene, int? Item), ItemWindow> _windows = [];

    public ObsSceneLayoutCoalescer(
        IEventBus eventBus,
        TimeProvider time,
        DetachedWork detached,
        ILogger<ObsSceneLayoutCoalescer> logger
    )
    {
        _detached = detached;
        _eventBus = eventBus;
        _time = time;
        _logger = logger;
    }

    public async Task SubmitAsync(
        ObsDashboardStateChangedEvent change,
        CancellationToken cancellationToken = default
    )
    {
        (Guid, string?, int?) key = (change.BroadcasterId, change.SceneName, change.SceneItemId);
        bool leading;

        lock (_gate)
        {
            leading = !_windows.TryGetValue(key, out ItemWindow? window);
            if (leading)
                _windows[key] = new(StartTimer(key));
            else
                window!.Pending = change;
        }

        if (leading)
            await _eventBus.PublishAsync(change, cancellationToken);
    }

    private ITimer StartTimer((Guid Channel, string? Scene, int? Item) key) =>
        _time.CreateTimer(
            state => _ = _detached.RunNow(stopping => CloseWindowAsync(key, stopping)),
            null,
            Window,
            Timeout.InfiniteTimeSpan
        );

    private async Task CloseWindowAsync(
        (Guid Channel, string? Scene, int? Item) key,
        CancellationToken ct
    )
    {
        ObsDashboardStateChangedEvent? pending;
        lock (_gate)
        {
            if (!_windows.TryGetValue(key, out ItemWindow? window))
                return;

            pending = window.Pending;
            window.Pending = null;
            if (pending is null)
            {
                _windows.Remove(key);
                window.Timer.Dispose();
                return;
            }

            // The trailing send opens the next window, so a long drag still sends once per 100 ms.
            window.Timer.Change(Window, Timeout.InfiniteTimeSpan);
        }

        try
        {
            await _eventBus.PublishAsync(pending, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "The trailing scene layout send failed for channel {Channel}.",
                key.Channel
            );
        }
    }

    private sealed class ItemWindow(ITimer timer)
    {
        public ITimer Timer { get; } = timer;

        public ObsDashboardStateChangedEvent? Pending { get; set; }
    }
}
