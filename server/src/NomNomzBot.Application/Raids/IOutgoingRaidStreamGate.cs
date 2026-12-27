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

namespace NomNomzBot.Application.Raids;

/// <summary>
/// The one rule for ending a broadcast during an outgoing raid: the stream stops only after Twitch committed
/// the raid. A stop asked for while a raid is started and not committed is held, and the commit signal runs it.
/// A cancelled raid, or no commit inside Twitch's raid window, drops the held stop and the stream keeps running.
/// It is also the one place that knows the raid that is going out, so the dashboard reads it here.
/// </summary>
public interface IOutgoingRaidStreamGate
{
    /// <summary>
    /// A raid out of the channel started: the countdown runs and can still be cancelled. Two reports of one raid
    /// stay one raid; the second only adds what the first did not know. Returns the start of the raid that is
    /// going out, which names that one raid in <see cref="IsCancelled"/> and <see cref="WaitUnlessCancelledAsync"/>.
    /// </summary>
    DateTimeOffset RaidStarted(Guid broadcasterId, OutgoingRaidTarget target);

    /// <summary>
    /// The raid was cancelled before it committed: a held stop is dropped. Twitch names the
    /// <paramref name="targetUserId"/>, so its late report of an earlier cancel never ends the raid after it.
    /// </summary>
    void RaidCancelled(Guid broadcasterId, string? targetUserId = null);

    /// <summary>True when the raid that started at <paramref name="raidStartedAt"/> was cancelled, also when a new raid is going out by now.</summary>
    bool IsCancelled(Guid broadcasterId, DateTimeOffset raidStartedAt);

    /// <summary>
    /// Waits the whole <paramref name="duration"/> and returns true, or returns false at once when the raid that
    /// started at <paramref name="raidStartedAt"/> is cancelled.
    /// </summary>
    Task<bool> WaitUnlessCancelledAsync(
        Guid broadcasterId,
        DateTimeOffset raidStartedAt,
        TimeSpan duration,
        CancellationToken ct = default
    );

    /// <summary>Twitch committed the raid. True when a held stop is owed and the caller must stop the stream now.</summary>
    bool RaidCommitted(Guid broadcasterId, OutgoingRaidTarget target);

    /// <summary>The raid that is going out, or how it just ended. Null when there is nothing to show.</summary>
    OutgoingRaidState? Current(Guid broadcasterId);

    /// <summary>Decides what a step that ends the broadcast does now. <see cref="StreamStopDecision.Held"/> records the stop as owed.</summary>
    StreamStopDecision RequestStreamStop(Guid broadcasterId);

    /// <summary>The stream was stopped after the commit: a later stop for the same raid is a calm no-op.</summary>
    void StreamStopped(Guid broadcasterId);
}
