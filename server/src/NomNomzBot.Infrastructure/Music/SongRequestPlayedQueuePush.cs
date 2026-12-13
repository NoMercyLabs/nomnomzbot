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

using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Music;

/// <summary>
/// The playback director removes a request from the queue the moment it starts playing, and announces it
/// with <see cref="SongRequestPlayedEvent"/> only. The overlay "Up Next" list is fed by queue pushes alone,
/// so without this push it keeps showing a song that already played (live 2026-12-12). The event is
/// published after the row left the queue, so the snapshot read here is already the new queue.
/// </summary>
public sealed class SongRequestPlayedQueuePush(IMusicService music, IEventBus eventBus)
    : IEventHandler<SongRequestPlayedEvent>
{
    public Task HandleAsync(
        SongRequestPlayedEvent @event,
        CancellationToken cancellationToken = default
    ) =>
        eventBus.PublishAsync(
            new SongRequestQueueChangedEvent
            {
                BroadcasterId = @event.BroadcasterId,
                Items = music.SnapshotQueue(@event.BroadcasterId.ToString()),
            },
            cancellationToken
        );
}
