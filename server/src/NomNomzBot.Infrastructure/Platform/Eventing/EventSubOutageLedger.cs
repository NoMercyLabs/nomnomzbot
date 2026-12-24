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

namespace NomNomzBot.Infrastructure.Platform.Eventing;

/// <summary>
/// Remembers which Twitch event sessions are in an unplanned outage and which channels were told, so a
/// retry storm posts ONE drop line per outage and the recovery line goes only to the chats that heard the
/// drop. A session that keeps opening and closing ends its outage every round, so a channel also has a quiet
/// time between two drop lines. In-memory on purpose: a restart ends the outage (the new process opens fresh
/// sessions).
/// </summary>
public sealed class EventSubOutageLedger(TimeProvider clock)
{
    /// <summary>How long a channel hears no second drop line.</summary>
    public static readonly TimeSpan QuietTime = TimeSpan.FromMinutes(30);

    private readonly ConcurrentDictionary<Guid, IReadOnlyList<Guid>> _outages = new();
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _lastDropLine = new();

    /// <summary>True when the channel may hear a drop line now; that starts its quiet time.</summary>
    public bool TryClaimDropLine(Guid channelId)
    {
        DateTimeOffset now = clock.GetUtcNow();
        if (!_lastDropLine.TryGetValue(channelId, out DateTimeOffset last))
            return _lastDropLine.TryAdd(channelId, now);

        return now - last >= QuietTime && _lastDropLine.TryUpdate(channelId, now, last);
    }

    /// <summary>True for the first drop of an outage; false while that outage is still open.</summary>
    public bool TryBegin(Guid ownerId) => _outages.TryAdd(ownerId, []);

    /// <summary>Notes the channels that heard the drop line of the open outage.</summary>
    public void RecordAnnounced(Guid ownerId, IReadOnlyList<Guid> channelIds)
    {
        if (_outages.TryGetValue(ownerId, out IReadOnlyList<Guid>? open))
            _outages.TryUpdate(ownerId, channelIds, open);
    }

    /// <summary>Closes the outage and returns the channels to tell; empty when no outage was open.</summary>
    public IReadOnlyList<Guid> End(Guid ownerId) =>
        _outages.TryRemove(ownerId, out IReadOnlyList<Guid>? channelIds) ? channelIds : [];
}
