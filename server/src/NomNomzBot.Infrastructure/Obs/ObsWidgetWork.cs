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

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using NomNomzBot.Domain.Widgets.Events;
using NomNomzBot.Infrastructure.Platform.Eventing;

namespace NomNomzBot.Infrastructure.Obs;

/// <summary>
/// What the bot changes in OBS after a widget is saved or deleted. The save does not wait for it, so the overlay shows
/// a new setting at once, however slow OBS answers. A singleton: the work outlives the handler that asked for it.
/// </summary>
public sealed class ObsWidgetWork(
    TimeProvider clock,
    DetachedWork detached,
    ILogger<ObsWidgetWork> logger
)
{
    /// <summary>How long OBS gets to report a width the bot set itself.</summary>
    public static readonly TimeSpan OwnWidthWindow = TimeSpan.FromSeconds(30);

    private readonly OrderedWork _work = new(logger, detached);
    private readonly ConcurrentDictionary<Guid, WidgetSettingsChangedEvent> _latest = new();
    private readonly ConcurrentDictionary<
        (Guid BroadcasterId, string InputName, int Width),
        DateTimeOffset
    > _ownWidths = new();

    public void Run(Guid broadcasterId, Func<Task> work) =>
        _work.Enqueue(broadcasterId.ToString(), work);

    /// <summary>Several saves in a row resize once, to the newest size.</summary>
    public void RunLatest(
        WidgetSettingsChangedEvent @event,
        Func<WidgetSettingsChangedEvent, Task> resize
    )
    {
        _latest[@event.WidgetId] = @event;
        Run(
            @event.BroadcasterId,
            () =>
                _latest.TryRemove(@event.WidgetId, out WidgetSettingsChangedEvent? latest) switch
                {
                    true => resize(latest),
                    false => Task.CompletedTask,
                }
        );
    }

    public void NoteOwnWidth(Guid broadcasterId, string inputName, int width)
    {
        DateTimeOffset now = clock.GetUtcNow();
        foreach (
            KeyValuePair<(Guid, string, int), DateTimeOffset> old in _ownWidths.Where(note =>
                now - note.Value > OwnWidthWindow
            )
        )
            _ownWidths.TryRemove(old);

        _ownWidths[(broadcasterId, inputName, width)] = now;
    }

    /// <summary>
    /// True for the report of a resize the bot made. A newer save can be stored by the time it arrives, and following
    /// the report would put the older width back.
    /// </summary>
    public bool IsOwnWidth(Guid broadcasterId, string inputName, int width) =>
        _ownWidths.TryGetValue((broadcasterId, inputName, width), out DateTimeOffset at)
        && clock.GetUtcNow() - at <= OwnWidthWindow;
}
