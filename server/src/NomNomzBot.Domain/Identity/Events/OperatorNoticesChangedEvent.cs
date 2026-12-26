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

namespace NomNomzBot.Domain.Identity.Events;

/// <summary>
/// A notice from a platform operator was sent, read or taken back. The inherited <c>BroadcasterId</c> is the
/// channel it is for. The operator hub pushes it, so every open page of that channel shows the new state.
/// </summary>
public sealed class OperatorNoticesChangedEvent : DomainEventBase
{
    /// <summary><c>sent</c> | <c>read</c> | <c>taken_back</c>.</summary>
    public required string Change { get; init; }

    /// <summary>The id of the notice.</summary>
    public required Guid NoticeId { get; init; }
}
