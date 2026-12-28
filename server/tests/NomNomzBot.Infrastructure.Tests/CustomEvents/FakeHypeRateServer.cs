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
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;
using Newtonsoft.Json.Linq;
using NomNomzBot.Infrastructure.CustomEvents.Sockets;

namespace NomNomzBot.Infrastructure.Tests.CustomEvents;

/// <summary>
/// A local WebSocket server that talks like HypeRate's: it says nothing until a client joins the device's channel,
/// then answers the join and sends one heart rate. The production connection reads and writes the client end.
/// </summary>
internal sealed class FakeHypeRateServer(string deviceId)
    : ICustomDataSocketFrameSource,
        IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly Channel<string> _received = Channel.CreateUnbounded<string>();
    private readonly SemaphoreSlim _handled = new(0);
    private readonly List<TcpClient> _lines = [];

    public List<Uri> ConnectedEndpoints { get; } = [];

    /// <summary>The next message a client sent.</summary>
    public async Task<JObject> ReceivedAsync()
    {
        using CancellationTokenSource patience = new(Patience);
        return JObject.Parse(await _received.Reader.ReadAsync(patience.Token));
    }

    /// <summary>True when the runner finished with one more message of the server.</summary>
    public Task<bool> HandledAsync() => _handled.WaitAsync(Patience);

    public void DropLine() => _lines[^1].Dispose();

    public async Task<ICustomDataSocketConnection> OpenAsync(Uri endpoint, CancellationToken ct)
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        TcpClient client = new();
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint, ct);
        TcpClient server = await listener.AcceptTcpClientAsync(ct);
        _lines.Add(server);
        ConnectedEndpoints.Add(endpoint);
        _ = ServeAsync(Wrap(server, isServer: true));
        return new Observed(
            new ClientWebSocketDataConnection(Wrap(client, isServer: false)),
            _handled
        );
    }

    public void Dispose()
    {
        foreach (TcpClient line in _lines)
            line.Dispose();
    }

    private static WebSocket Wrap(TcpClient line, bool isServer) =>
        WebSocket.CreateFromStream(
            line.GetStream(),
            new WebSocketCreationOptions { IsServer = isServer }
        );

    private async Task ServeAsync(WebSocket socket)
    {
        byte[] buffer = new byte[4096];
        try
        {
            while (socket.State == WebSocketState.Open)
            {
                WebSocketReceiveResult result = await socket.ReceiveAsync(
                    new ArraySegment<byte>(buffer),
                    CancellationToken.None
                );
                if (result.MessageType != WebSocketMessageType.Text)
                    return;

                string message = Encoding.UTF8.GetString(buffer, 0, result.Count);
                _received.Writer.TryWrite(message);
                await AnswerAsync(socket, JObject.Parse(message));
            }
        }
        catch (Exception ex)
            when (ex is WebSocketException or IOException or ObjectDisposedException)
        {
            // The test or the runner ended the line.
        }
    }

    private async Task AnswerAsync(WebSocket socket, JObject message)
    {
        string topic = $"hr:{deviceId}";
        if ((string?)message["event"] != "phx_join" || (string?)message["topic"] != topic)
            return;

        await SayAsync(
            socket,
            $$$"""{"topic":"{{{topic}}}","event":"phx_reply","payload":{"status":"ok","response":{}},"ref":1}"""
        );
        await SayAsync(
            socket,
            $$$"""{"topic":"{{{topic}}}","event":"hr_update","payload":{"hr":72},"ref":null}"""
        );
    }

    private static Task SayAsync(WebSocket socket, string message) =>
        socket.SendAsync(
            new ArraySegment<byte>(Encoding.UTF8.GetBytes(message)),
            WebSocketMessageType.Text,
            endOfMessage: true,
            CancellationToken.None
        );

    /// <summary>The production connection, telling the test each time the runner took a message in.</summary>
    private sealed class Observed(ICustomDataSocketConnection inner, SemaphoreSlim handled)
        : ICustomDataSocketConnection
    {
        public async IAsyncEnumerable<string?> ReceiveAsync(
            [EnumeratorCancellation] CancellationToken ct
        )
        {
            await foreach (string? message in inner.ReceiveAsync(ct))
            {
                yield return message;
                handled.Release();
            }
        }

        public Task SendAsync(string message, CancellationToken ct) => inner.SendAsync(message, ct);

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
