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
using System.Text.Json;
using System.Web;
using NomNomzBot.Application.CustomEvents.Services;

namespace NomNomzBot.Infrastructure.CustomEvents.Sockets;

/// <summary>One feed's connection, resolved: where to dial, what to say there and which messages are data.</summary>
internal sealed record CustomDataSocketDial(
    Uri Endpoint,
    string? OpeningMessage,
    CustomDataSocketHeartbeat? Heartbeat,
    string? DataPath
)
{
    private const string ValuePlaceholder = "{value}";

    /// <summary>Null when the protocol needs a value that the address does not give.</summary>
    public static CustomDataSocketDial? For(Uri endpoint, CustomDataSocketProtocol? protocol)
    {
        string? value = protocol?.AddressParameter switch
        {
            { } name => HttpUtility.ParseQueryString(endpoint.Query)[name]?.Trim(),
            null => null,
        };
        if (protocol?.AddressParameter is not null && string.IsNullOrEmpty(value))
            return null;

        string? opening = protocol?.OpeningMessage?.Replace(
            ValuePlaceholder,
            JsonEncodedText.Encode(value ?? string.Empty).ToString(),
            StringComparison.Ordinal
        );
        return new(endpoint, opening, protocol?.Heartbeat, protocol?.DataPath);
    }

    /// <summary>Replies and other service messages must not reach ingest: each ingested message fires events.</summary>
    public bool IsData(string frame) =>
        DataPath is null || CustomDataPayload.ReadObject(frame)?.SelectToken(DataPath) is not null;

    /// <summary>Sends the heartbeat until the connection ends; returns at once when there is none.</summary>
    public async Task SendHeartbeatsAsync(
        ICustomDataSocketConnection connection,
        TimeProvider clock,
        CancellationToken ct
    )
    {
        if (Heartbeat is null)
            return;

        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(Heartbeat.Every, clock, ct);
                await connection.SendAsync(Heartbeat.Message, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // The connection is closing.
        }
        catch (Exception ex)
            when (ex is WebSocketException or IOException or ObjectDisposedException)
        {
            // A broken line also ends the receive side, which reports it and reconnects.
        }
    }
}
