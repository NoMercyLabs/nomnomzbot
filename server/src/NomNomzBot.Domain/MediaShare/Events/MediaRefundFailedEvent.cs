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

namespace NomNomzBot.Domain.MediaShare.Events;

/// <summary>
/// The entry cost of a media request could not be given back. The request keeps its ledger reference, so the
/// refund is still owed, and the streamer and moderators get a notice.
/// </summary>
[Event(visibility: EventVisibility.Internal)]
public sealed class MediaRefundFailedEvent : DomainEventBase
{
    /// <summary>The media request the viewer paid for.</summary>
    public required Guid RequestId { get; init; }

    /// <summary>What the viewer paid, 0 when the ledger entry is gone.</summary>
    public required long Amount { get; init; }
}
