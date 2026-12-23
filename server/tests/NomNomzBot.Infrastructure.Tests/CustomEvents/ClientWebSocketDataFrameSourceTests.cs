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

using System.Net;
using System.Net.Sockets;
using FluentAssertions;
using NomNomzBot.Infrastructure.CustomEvents.Sockets;

namespace NomNomzBot.Infrastructure.Tests.CustomEvents;

/// <summary>
/// Proves the socket feed transport checks the address it really dials: a name or literal that lands on this
/// machine is refused, and the listener that waits there never sees a connection.
/// </summary>
public sealed class ClientWebSocketDataFrameSourceTests
{
    [Theory]
    [InlineData("localhost")]
    [InlineData("127.0.0.1")]
    public async Task A_loopback_address_is_refused_before_a_connection_is_made(string host)
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));

        Exception? refusal = await Record.ExceptionAsync(() =>
            ReadAllAsync(new Uri($"wss://{host}:{port}/"), timeout.Token)
        );

        listener.Pending().Should().BeFalse("no connection may reach a loopback address");
        refusal.Should().NotBeNull();
        refusal!.ToString().Should().Contain("non-public address");
    }

    private static async Task ReadAllAsync(Uri endpoint, CancellationToken ct)
    {
        ClientWebSocketDataFrameSource source = new();
        await foreach (string frame in source.ConnectAndReceiveAsync(endpoint, ct))
            frame.Should().BeNull("a refused connection yields no frame");
    }
}
