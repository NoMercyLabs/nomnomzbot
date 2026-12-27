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

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Vts.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Vts.Entities;
using NomNomzBot.Infrastructure.Obs.Bridge;

namespace NomNomzBot.Infrastructure.Vts.Transport;

/// <summary>
/// The SaaS/remote VTS transport (vtube-studio.md D1): ONE browser-source relay carries both OBS and
/// VTS — commands ride the SAME leader election, pusher, and command book as the OBS bridge, with a
/// <c>vts_request</c> payload kind the bridge executes against local <c>ws://localhost:8001</c>.
/// No leader online → <c>VTS_BRIDGE_OFFLINE</c> (graceful, never silent).
/// </summary>
public sealed class BridgeVtsTransport : IVtsTransport
{
    private static readonly JsonSerializerOptions WireJson = new(JsonSerializerDefaults.Web);

    private readonly ObsBridgeRoundTrip _roundTrip;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IEventBus _eventBus;
    private readonly TimeProvider _clock;

    public BridgeVtsTransport(
        ObsBridgeRoundTrip roundTrip,
        IServiceScopeFactory scopeFactory,
        IEventBus eventBus,
        TimeProvider clock
    )
    {
        _roundTrip = roundTrip;
        _scopeFactory = scopeFactory;
        _eventBus = eventBus;
        _clock = clock;
    }

    public async Task<Result<string>> RequestAsync(
        Guid broadcasterId,
        string requestType,
        string? dataJson,
        CancellationToken ct = default
    )
    {
        ObsBridgeRoundTripOutcome outcome = await _roundTrip.SendAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            await PayloadAsync(broadcasterId, requestType, dataJson, ct),
            ct
        );
        await RecordAsync(broadcasterId, outcome, ct);
        return ToResult(outcome);
    }

    /// <summary>
    /// The one-time approval over the bridge: a harmless request makes the page ask VTube Studio for its
    /// key, and the answer comes after the streamer clicks Allow.
    /// </summary>
    public async Task<Result> ApproveAsync(
        Guid broadcasterId,
        TimeSpan window,
        CancellationToken ct = default
    )
    {
        ObsBridgeRoundTripOutcome outcome = await _roundTrip.SendAndWaitAsync(
            broadcasterId,
            Guid.CreateVersion7(),
            await PayloadAsync(broadcasterId, "APIStateRequest", null, ct),
            window,
            ct
        );
        await RecordAsync(broadcasterId, outcome, ct);
        Result<string> answer = ToResult(outcome);
        return answer.IsSuccess switch
        {
            true => Result.Success(),
            false => Result.Failure(answer.ErrorMessage!, answer.ErrorCode!),
        };
    }

    // Every command carries the chosen events, so the page subscribes what a direct link would.
    private async Task<string> PayloadAsync(
        Guid broadcasterId,
        string requestType,
        string? dataJson,
        CancellationToken ct
    )
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        VtsConnection? connection = await db.VtsConnections.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId,
            ct
        );
        return JsonSerializer.Serialize(
            new
            {
                kind = "vts_request",
                requestType,
                data = dataJson ?? "{}",
                events = DirectVtsTransport.MaskedEvents(connection?.EventSubscriptionsMask ?? 0),
            },
            WireJson
        );
    }

    private static Result<string> ToResult(ObsBridgeRoundTripOutcome outcome) =>
        outcome.State switch
        {
            ObsBridgeRoundTripState.Acked when outcome.Ack!.Ok => Result.Success(
                outcome.Ack.DataJson ?? "{}"
            ),
            ObsBridgeRoundTripState.Acked when IsLinkDown(outcome.Ack!) => Result.Failure<string>(
                outcome.Ack!.Error ?? "The bridge could not reach VTube Studio.",
                "VTS_NOT_CONNECTED"
            ),
            ObsBridgeRoundTripState.Acked => Result.Failure<string>(
                outcome.Ack!.Error ?? "VTS rejected the request.",
                "VTS_ERROR"
            ),
            ObsBridgeRoundTripState.Offline => Result.Failure<string>(
                "No bridge is connected for this channel.",
                "VTS_BRIDGE_OFFLINE"
            ),
            ObsBridgeRoundTripState.Timeout => Result.Failure<string>(
                "The bridge did not answer within the timeout.",
                "VTS_TIMEOUT"
            ),
            _ => Result.Failure<string>(
                "The bridge disconnected mid-command.",
                "VTS_BRIDGE_OFFLINE"
            ),
        };

    // The page marks an answer VTube Studio never gave; an error without the mark came from VTube Studio
    // or from an older page, and says nothing about the link.
    private static bool IsLinkDown(ObsBridgeAck ack) =>
        !ack.Ok && ack.DataJson?.Contains("\"linkDown\":true", StringComparison.Ordinal) is true;

    private async Task RecordAsync(
        Guid broadcasterId,
        ObsBridgeRoundTripOutcome outcome,
        CancellationToken ct
    )
    {
        string? status = outcome.State switch
        {
            ObsBridgeRoundTripState.Acked when outcome.Ack!.Ok => VtsLinkStatus.Connected,
            ObsBridgeRoundTripState.Acked when !IsLinkDown(outcome.Ack!) => null,
            _ => VtsLinkStatus.Error,
        };
        if (status is null)
            return;

        using IServiceScope scope = _scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        VtsConnection? connection = await db.VtsConnections.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId,
            ct
        );
        // Only a change is news: the dashboard reads the lists again on each one.
        if (connection is null || connection.Status == status)
            return;

        await VtsLinkStatus.SaveAsync(db, _eventBus, _clock, connection, status);
    }
}
