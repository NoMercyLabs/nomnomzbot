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

using NomNomzBot.Domain.Stream.AdScheduler;

namespace NomNomzBot.Application.AdScheduler;

/// <summary>What chat and the stream did lately, per channel, held in memory.</summary>
public sealed record ChannelActivitySnapshot(
    double MessagesPerMinute,
    int UniqueChatters,
    double BaselineMessagesPerMinute,
    IReadOnlyDictionary<AdHoldOffKind, DateTimeOffset> LastEvents,
    DateTimeOffset? NextAdAt
);

/// <summary>
/// The rolling chat rate and the latest big moments of each channel. The event handlers write it; the ad scheduler
/// and the dashboard read it.
/// </summary>
public interface IChannelActivitySignal
{
    void RecordChat(Guid broadcasterId, string userId, DateTimeOffset at);

    void RecordEvent(Guid broadcasterId, AdHoldOffKind kind, DateTimeOffset at);

    void RecordNextAd(Guid broadcasterId, DateTimeOffset? nextAdAt);

    ChannelActivitySnapshot GetSnapshot(Guid broadcasterId, DateTimeOffset now);
}
