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
using NomNomzBot.Infrastructure.Platform.Deployment;
using NomNomzBot.Infrastructure.Sandbox;

namespace NomNomzBot.Infrastructure.Obs.Transport;

/// <summary>
/// The duplex text-frame seam the direct OBS transport speaks over — exists so tests drive the full
/// Hello → Identify → request/response/event protocol over an in-memory pair, no real socket.
/// (The EventSub <c>IWebSocketChannel</c> seam is receive-only, so OBS gets its own.)
/// </summary>
public interface IObsSocket : IAsyncDisposable
{
    Task SendAsync(string frameJson, CancellationToken ct);

    /// <summary>The next text frame, or null when the socket closed.</summary>
    Task<string?> ReceiveTextAsync(CancellationToken ct);
}

/// <summary>Dials an OBS-WebSocket endpoint. The production impl wraps <see cref="ClientWebSocket"/>.</summary>
public interface IObsSocketFactory
{
    Task<IObsSocket> ConnectAsync(Uri uri, CancellationToken ct);
}

/// <summary>
/// Production factory over <see cref="ClientWebSocket"/> with per-connection send serialization. On the hosted
/// bot the dial goes through the shared egress guard, which checks the address it connects to after the lookup.
/// </summary>
public sealed class ClientObsSocketFactory(DeploymentContext deployment) : IObsSocketFactory
{
    // One guarded pool for the process; the invoker holds no per-connection state.
    private static readonly HttpMessageInvoker PublicOnly = new(EgressHttpClient.CreateHandler());

    public async Task<IObsSocket> ConnectAsync(Uri uri, CancellationToken ct)
    {
        ClientWebSocket socket = new();
        // obs-websocket offers msgpack too; we always speak JSON.
        socket.Options.AddSubProtocol("obswebsocket.json");
        try
        {
            if (DirectLinkAddress.PublicOnly(deployment))
                await socket.ConnectAsync(uri, PublicOnly, ct);
            else
                await socket.ConnectAsync(uri, ct);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
        return new ClientObsSocket(socket);
    }

    private sealed class ClientObsSocket : IObsSocket
    {
        private const int ReceiveBufferBytes = 32 * 1024;

        private readonly ClientWebSocket _socket;
        private readonly SemaphoreSlim _sendGate = new(1, 1);

        public ClientObsSocket(ClientWebSocket socket)
        {
            _socket = socket;
        }

        public async Task SendAsync(string frameJson, CancellationToken ct)
        {
            await _sendGate.WaitAsync(ct);
            try
            {
                await _socket.SendAsync(
                    Encoding.UTF8.GetBytes(frameJson),
                    WebSocketMessageType.Text,
                    endOfMessage: true,
                    ct
                );
            }
            finally
            {
                _sendGate.Release();
            }
        }

        public async Task<string?> ReceiveTextAsync(CancellationToken ct)
        {
            byte[] buffer = new byte[ReceiveBufferBytes];
            using MemoryStream frame = new();
            while (true)
            {
                WebSocketReceiveResult received;
                try
                {
                    received = await _socket.ReceiveAsync(buffer, ct);
                }
                catch (WebSocketException)
                {
                    return null;
                }

                if (received.MessageType == WebSocketMessageType.Close)
                    return null;
                frame.Write(buffer, 0, received.Count);
                if (received.EndOfMessage)
                    return Encoding.UTF8.GetString(frame.ToArray());
            }
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                if (_socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                    await _socket.CloseAsync(
                        WebSocketCloseStatus.NormalClosure,
                        "shutdown",
                        CancellationToken.None
                    );
            }
            catch (WebSocketException)
            {
                // Already gone.
            }
            finally
            {
                _socket.Dispose();
            }
        }
    }
}
