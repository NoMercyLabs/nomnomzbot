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

using System.Buffers;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text;
using NomNomzBot.Infrastructure.Sandbox;

namespace NomNomzBot.Infrastructure.CustomEvents.Sockets;

/// <summary>
/// The raw transport under the custom-data socket ingress runner (custom-events.md D2 <c>socket</c>): open a
/// connection to a fully-resolved <c>wss://</c> endpoint. A seam so <see cref="CustomDataSocketHostedService"/>
/// is provable without a live provider socket; the production implementation is
/// <see cref="ClientWebSocketDataFrameSource"/>. The auth secret is already baked into <c>endpoint</c>
/// (Pulsoid/HypeRate carry it as a query parameter), so the transport needs only the URI. Opening throws when the
/// connection is refused; the runner owns backoff/reconnect.
/// </summary>
internal interface ICustomDataSocketFrameSource
{
    Task<ICustomDataSocketConnection> OpenAsync(Uri endpoint, CancellationToken ct);
}

/// <summary>One open connection. Receiving ends when the peer closes, and throws when the line breaks.</summary>
internal interface ICustomDataSocketConnection : IAsyncDisposable
{
    /// <summary>The inbound text messages; null stands for a message that cannot be read.</summary>
    IAsyncEnumerable<string?> ReceiveAsync(CancellationToken ct);

    /// <summary>Sends one text message. Throws when the line is broken.</summary>
    Task SendAsync(string message, CancellationToken ct);
}

/// <summary>The production transport: one <see cref="ClientWebSocket"/> per connection.</summary>
internal sealed class ClientWebSocketDataFrameSource : ICustomDataSocketFrameSource
{
    /// <summary>The shared egress dial: it checks the resolved address and connects to that same address.</summary>
    private static readonly HttpMessageInvoker Dialer = new(EgressHttpClient.CreateHandler());

    public async Task<ICustomDataSocketConnection> OpenAsync(Uri endpoint, CancellationToken ct)
    {
        ClientWebSocket socket = new();
        try
        {
            await socket.ConnectAsync(endpoint, Dialer, ct);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
        return new ClientWebSocketDataConnection(socket);
    }
}

/// <summary>
/// Frame reassembly across partial receives, and a hard per-frame byte cap (mirrors the ingest raw cap,
/// custom-events.md D4) so a runaway stream can never hand an unbounded — or truncated — payload to ingest.
/// Binary frames are skipped (every supported provider speaks text).
/// </summary>
internal sealed class ClientWebSocketDataConnection(WebSocket socket) : ICustomDataSocketConnection
{
    private const int ReceiveBufferBytes = 16 * 1024;

    private const int MaxFrameBytes = CustomDataPayload.MaxBytes;

    public ValueTask DisposeAsync()
    {
        socket.Dispose();
        return ValueTask.CompletedTask;
    }

    public Task SendAsync(string message, CancellationToken ct) =>
        socket.SendAsync(
            new ArraySegment<byte>(Encoding.UTF8.GetBytes(message)),
            WebSocketMessageType.Text,
            endOfMessage: true,
            ct
        );

    public async IAsyncEnumerable<string?> ReceiveAsync(
        [EnumeratorCancellation] CancellationToken ct
    )
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(ReceiveBufferBytes);
        try
        {
            // Frames reassemble as BYTES and decode once complete — decoding per chunk would tear a
            // multibyte UTF-8 character split across two receives.
            using MemoryStream frame = new();
            bool overCap = false;
            while (socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                WebSocketReceiveResult result = await socket.ReceiveAsync(new(buffer), ct);
                if (result.MessageType == WebSocketMessageType.Close)
                    yield break;
                if (result.MessageType != WebSocketMessageType.Text)
                    continue; // binary frames carry nothing we ingest.

                // Over-cap frames are drained to their end and reported as unreadable — never yielded as a
                // truncated fragment that ingest would treat as a complete payload.
                if (overCap || frame.Length + result.Count > MaxFrameBytes)
                    overCap = true;
                else
                    frame.Write(buffer, 0, result.Count);

                if (!result.EndOfMessage)
                    continue;

                if (overCap)
                {
                    frame.SetLength(0);
                    overCap = false;
                    yield return null;
                    continue;
                }

                string complete = Encoding.UTF8.GetString(frame.GetBuffer(), 0, (int)frame.Length);
                frame.SetLength(0);
                yield return complete;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
