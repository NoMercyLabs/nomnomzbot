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

using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Domain.Music.Events;

/// <summary>
/// A song request left the queue without playing: its start failed twice, or its video was removed because
/// YouTube was turned off. Published after the row is gone, so the queue shown to viewers can refresh.
/// </summary>
public sealed class SongRequestDroppedEvent : DomainEventBase
{
    /// <summary>The queue row's id: its short code, or track and requester for a row without one.</summary>
    public required string ItemId { get; init; }

    /// <summary>The id of the track at the music service.</summary>
    public required string TrackUri { get; init; }
}
