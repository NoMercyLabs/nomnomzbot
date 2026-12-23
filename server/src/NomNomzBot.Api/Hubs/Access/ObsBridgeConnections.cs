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
using Microsoft.AspNetCore.SignalR;

namespace NomNomzBot.Api.Hubs.Access;

/// <summary>This process's authenticated bridge connections and the token each one came in with.</summary>
public sealed class ObsBridgeConnections
{
    private readonly ConcurrentDictionary<
        string,
        (HubCallerContext Context, Guid BroadcasterId, string TokenHash)
    > _connections = new();

    public void Track(HubCallerContext context, Guid broadcasterId, string tokenHash) =>
        _connections[context.ConnectionId] = (context, broadcasterId, tokenHash);

    public void Remove(string connectionId) => _connections.TryRemove(connectionId, out _);

    public IReadOnlyList<(
        HubCallerContext Context,
        Guid BroadcasterId,
        string TokenHash
    )> Snapshot() => [.. _connections.Values];
}
