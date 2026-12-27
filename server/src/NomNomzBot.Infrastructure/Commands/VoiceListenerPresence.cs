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
using NomNomzBot.Application.Commands.Services;

namespace NomNomzBot.Infrastructure.Commands;

/// <inheritdoc cref="IVoiceListenerPresence"/>
public sealed class VoiceListenerPresence(TimeProvider clock) : IVoiceListenerPresence
{
    // The tab reports every 20 seconds, but Chrome may slow a hidden tab's timers to once a minute.
    private static readonly TimeSpan OpenFor = TimeSpan.FromSeconds(90);

    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _lastSeen = new();

    public void Seen(Guid broadcasterId) => _lastSeen[broadcasterId] = clock.GetUtcNow();

    public bool IsOpen(Guid broadcasterId) =>
        _lastSeen.TryGetValue(broadcasterId, out DateTimeOffset seen)
        && clock.GetUtcNow() - seen <= OpenFor;
}
