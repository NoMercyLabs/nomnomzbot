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

namespace NomNomzBot.Domain.Platform;

/// <summary>
/// Marks an event type that can carry a continuous live signal, which is only worth something at the moment
/// it arrives. When <see cref="IsLiveOnly"/> is true the event store keeps no journal row; the post-commit
/// hooks and the live handlers still receive the event.
/// </summary>
public interface ILiveOnlyEvent : IDomainEvent
{
    /// <summary>True when this one event must not be saved.</summary>
    bool IsLiveOnly { get; }
}
