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
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;

namespace NomNomzBot.Api.Tests.AutomationStream;

/// <summary>A real socket on the automation stream, read the way a third-party client reads it.</summary>
internal sealed class AutomationStreamTestClient : IDisposable
{
    // A failsafe only: a passing test never waits for it. It turns a hang into a named failure.
    private static readonly TimeSpan HangLimit = TimeSpan.FromSeconds(20);

    private readonly WebSocket _socket;

    private AutomationStreamTestClient(WebSocket socket)
    {
        _socket = socket;
    }

    public static async Task<AutomationStreamTestClient> ConnectAsync(TestServer server)
    {
        WebSocket socket = await server
            .CreateWebSocketClient()
            .ConnectAsync(
                new Uri(server.BaseAddress, "automation/v1/stream"),
                CancellationToken.None
            );
        return new(socket);
    }

    public async Task SendAsync(string frame)
    {
        using CancellationTokenSource hang = new(HangLimit);
        await _socket.SendAsync(
            Encoding.UTF8.GetBytes(frame),
            WebSocketMessageType.Text,
            endOfMessage: true,
            hang.Token
        );
    }

    public Task SendAsync(object frame) => SendAsync(JsonSerializer.Serialize(frame));

    /// <summary>The next text frame, or null when the server closed the socket with a close frame.</summary>
    public async Task<JsonElement?> ReceiveAsync()
    {
        using CancellationTokenSource hang = new(HangLimit);
        byte[] buffer = new byte[64 * 1024];
        using MemoryStream frame = new();
        WebSocketReceiveResult received;
        do
        {
            received = await _socket.ReceiveAsync(buffer, hang.Token);
            if (received.MessageType == WebSocketMessageType.Close)
                return null;
            frame.Write(buffer, 0, received.Count);
        } while (!received.EndOfMessage);

        using JsonDocument document = JsonDocument.Parse(frame.ToArray());
        return document.RootElement.Clone();
    }

    /// <summary>Reads the hello, signs in and subscribes to every event.</summary>
    public async Task SignInAsync(string secret)
    {
        await ReceiveAsync();
        await RequestAsync(
            new
            {
                op = "authenticate",
                id = "a1",
                token = secret,
            }
        );
        await RequestAsync(
            new
            {
                op = "subscribe",
                id = "s1",
                events = new[] { "*" },
            }
        );
    }

    public async Task<JsonElement> RequestAsync(object frame)
    {
        await SendAsync(frame);
        return await ReceiveAsync()
            ?? throw new InvalidOperationException("The socket closed instead of answering.");
    }

    public void Dispose() => _socket.Dispose();
}
