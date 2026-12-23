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

/// <summary>This process's open connections of one signed-in hub.</summary>
public abstract class SignedInConnections
{
    private readonly ConcurrentDictionary<string, SignedInConnection> _connections = new();

    public SignedInConnection Track(HubCallerContext context) =>
        _connections.GetOrAdd(context.ConnectionId, _ => new SignedInConnection(context));

    public SignedInConnection? Find(string connectionId) =>
        _connections.GetValueOrDefault(connectionId);

    public SignedInConnection? Remove(string connectionId) =>
        _connections.TryRemove(connectionId, out SignedInConnection? removed) ? removed : null;

    public IReadOnlyList<SignedInConnection> Snapshot() => [.. _connections.Values];
}
