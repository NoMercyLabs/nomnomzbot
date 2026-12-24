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

namespace NomNomzBot.Infrastructure.Platform.Transport.Helix;

/// <summary>
/// Remembers which rejected Twitch sign-ins were already reported, so a dead one is one journal event and not one
/// per call. Process-wide, because the transport that asks is scoped. A call that works again forgets the report.
/// </summary>
public sealed class TwitchReauthLedger
{
    private readonly ConcurrentDictionary<
        (Guid? BroadcasterId, string ServiceName, string Call),
        byte
    > _reported = new();

    /// <summary>True the first time this rejection is seen since the last call that worked.</summary>
    /// <param name="broadcasterId">The channel whose sign-in was rejected; null for the shared bot.</param>
    /// <param name="serviceName">Which sign-in: the streamer's or the bot's.</param>
    /// <param name="call">The one endpoint that was refused, or empty when the whole sign-in is dead.</param>
    public bool TryReport(Guid? broadcasterId, string serviceName, string call) =>
        _reported.TryAdd((broadcasterId, serviceName, call), 0);

    public void Clear(Guid? broadcasterId, string serviceName, string call) =>
        _reported.TryRemove((broadcasterId, serviceName, call), out _);
}
