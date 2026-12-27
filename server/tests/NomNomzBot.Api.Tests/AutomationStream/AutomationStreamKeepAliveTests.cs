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

using System.Net.WebSockets;
using FluentAssertions;
using NomNomzBot.Api.AutomationStream;

namespace NomNomzBot.Api.Tests.AutomationStream;

/// <summary>
/// A quiet stream stays open. On 2026-12-27 the Stream Deck plugin reconnected every 50 seconds, because the bot
/// sent its sign of life every two minutes and the plugin waits 45 seconds.
/// </summary>
public class AutomationStreamKeepAliveTests
{
    private static readonly TimeSpan PluginHangsUpAfter = TimeSpan.FromSeconds(45);

    [Fact]
    public void Two_pings_reach_the_plugin_before_it_hangs_up()
    {
        (AutomationStreamEndpoint.SocketOptions.KeepAliveInterval * 2)
            .Should()
            .BeLessThan(PluginHangsUpAfter);
    }

    [Fact]
    public async Task The_sign_of_life_is_a_ping_because_the_plugin_ignores_a_pong()
    {
        using MemoryStream sent = new();
        using WebSocket socket = WebSocket.CreateFromStream(
            new WriteOnlyPipe(sent),
            new WebSocketCreationOptions
            {
                IsServer = true,
                KeepAliveInterval = TimeSpan.FromMilliseconds(50),
                KeepAliveTimeout = AutomationStreamEndpoint.SocketOptions.KeepAliveTimeout,
            }
        );

        await Task.Delay(TimeSpan.FromMilliseconds(500));

        const byte finalPingFrame = 0x89;
        sent.ToArray().Should().NotBeEmpty().And.HaveElementAt(0, finalPingFrame);
    }

    /// <summary>Keeps what the socket writes; a read waits forever, like a client that says nothing.</summary>
    private sealed class WriteOnlyPipe(MemoryStream sent) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default
        )
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        public override ValueTask WriteAsync(
            ReadOnlyMemory<byte> buffer,
            CancellationToken cancellationToken = default
        ) => sent.WriteAsync(buffer, cancellationToken);

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            sent.Write(buffer, offset, count);

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
