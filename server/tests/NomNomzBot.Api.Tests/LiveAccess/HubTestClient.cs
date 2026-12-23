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
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;

namespace NomNomzBot.Api.Tests.LiveAccess;

/// <summary>A real hub connection to the test host, speaking the SignalR JSON protocol over a WebSocket.</summary>
public sealed class HubTestClient : IAsyncDisposable
{
    private const char RecordEnd = '\u001e';
    private const int InvocationType = 1;
    private const int CompletionType = 3;
    private const int CloseType = 7;

    // A failsafe against a hung test only; no test passes or fails because this time passed.
    private static readonly TimeSpan HangLimit = TimeSpan.FromSeconds(20);

    private readonly WebSocket _socket;
    private readonly Queue<JsonNode> _pending = new();
    private readonly List<byte> _buffer = [];
    private int _invocations;

    private HubTestClient(WebSocket socket) => _socket = socket;

    public static async Task<HubTestClient> ConnectAsync(
        TestServer server,
        string path,
        string? accessToken = null
    )
    {
        string query = accessToken switch
        {
            null => string.Empty,
            _ => $"?access_token={Uri.EscapeDataString(accessToken)}",
        };
        using CancellationTokenSource hang = new(HangLimit);
        WebSocket socket = await server
            .CreateWebSocketClient()
            .ConnectAsync(new Uri($"ws://localhost{path}{query}"), hang.Token);
        HubTestClient client = new(socket);
        await client.SendAsync(new JsonObject { ["protocol"] = "json", ["version"] = 1 });
        await client.ReadRecordAsync(hang.Token);
        return client;
    }

    /// <summary>Calls a hub method and returns its result.</summary>
    public async Task<JsonNode?> InvokeAsync(string target, params object[] arguments)
    {
        string invocationId = (++_invocations).ToString();
        await SendAsync(
            new JsonObject
            {
                ["type"] = InvocationType,
                ["invocationId"] = invocationId,
                ["target"] = target,
                ["arguments"] = JsonSerializer.SerializeToNode(arguments),
            }
        );

        List<JsonNode> pushes = [];
        using CancellationTokenSource hang = new(HangLimit);
        while (true)
        {
            JsonNode record =
                await ReadRecordAsync(hang.Token)
                ?? throw new InvalidOperationException($"The connection closed during {target}.");
            int type = record["type"]!.GetValue<int>();
            if (
                type == CompletionType
                && record["invocationId"]!.GetValue<string>() == invocationId
            )
            {
                record["error"].Should().BeNull();
                foreach (JsonNode push in pushes)
                    _pending.Enqueue(push);
                return record["result"]?.DeepClone();
            }
            if (type == InvocationType)
                pushes.Add(record);
        }
    }

    /// <summary>Returns once the hub runs this connection's calls, which is after its connect work.</summary>
    public async Task ReadyAsync()
    {
        string invocationId = (++_invocations).ToString();
        await SendAsync(
            new JsonObject
            {
                ["type"] = InvocationType,
                ["invocationId"] = invocationId,
                ["target"] = "NoSuchMethod",
                ["arguments"] = new JsonArray(),
            }
        );
        using CancellationTokenSource hang = new(HangLimit);
        while (await ReadRecordAsync(hang.Token) is { } record)
            if (record["type"]!.GetValue<int>() == CompletionType)
                return;
        throw new InvalidOperationException("The connection closed before it was ready.");
    }

    /// <summary>The next message the server pushes to this connection.</summary>
    public async Task<(string Target, JsonArray Arguments)> NextPushAsync()
    {
        using CancellationTokenSource hang = new(HangLimit);
        while (true)
        {
            if (!_pending.TryDequeue(out JsonNode? record))
                record =
                    await ReadRecordAsync(hang.Token)
                    ?? throw new InvalidOperationException("The connection closed.");
            if (record["type"]!.GetValue<int>() == InvocationType)
                return (record["target"]!.GetValue<string>(), record["arguments"]!.AsArray());
        }
    }

    /// <summary>Reads until the server ends the connection. A connection that stays open fails the test.</summary>
    public async Task ShouldBeClosedByServerAsync()
    {
        // One limit for the whole wait: the server's keep-alive pings would renew a limit per message.
        using CancellationTokenSource hang = new(HangLimit);
        while (await ReadRecordAsync(hang.Token) is { } record)
            if (record["type"]!.GetValue<int>() == CloseType)
                return;
    }

    private async Task SendAsync(JsonNode message)
    {
        using CancellationTokenSource hang = new(HangLimit);
        await _socket.SendAsync(
            Encoding.UTF8.GetBytes(message.ToJsonString() + RecordEnd),
            WebSocketMessageType.Text,
            endOfMessage: true,
            hang.Token
        );
    }

    // Null once the server closed the socket.
    private async Task<JsonNode?> ReadRecordAsync(CancellationToken hang)
    {
        byte[] chunk = new byte[4096];
        int end;
        while ((end = _buffer.IndexOf((byte)RecordEnd)) < 0)
        {
            WebSocketReceiveResult received;
            try
            {
                received = await _socket.ReceiveAsync(new ArraySegment<byte>(chunk), hang);
            }
            catch (IOException)
            {
                return null;
            }
            if (received.MessageType == WebSocketMessageType.Close)
                return null;
            _buffer.AddRange(chunk.AsSpan(0, received.Count));
        }

        string json = Encoding.UTF8.GetString([.. _buffer[..end]]);
        _buffer.RemoveRange(0, end + 1);
        return JsonNode.Parse(json);
    }

    public ValueTask DisposeAsync()
    {
        _socket.Dispose();
        return ValueTask.CompletedTask;
    }
}
