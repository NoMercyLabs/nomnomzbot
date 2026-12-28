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
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Domain.Obs.Entities;
using NomNomzBot.Domain.Obs.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Sandbox;

namespace NomNomzBot.Infrastructure.Obs.Transport;

/// <summary>
/// The self-host OBS transport (obs-control.md §3.2/D1): the server holds one OBS-WebSocket v5
/// connection per channel to the channel's OWN configured endpoint (no other host is ever dialed —
/// no SSRF surface). <see cref="ObsDirectConnectionKeeper"/> dials every enabled direct channel and redials
/// after a drop; a send also dials when no session is live. Hello (op 0) → Identify (op 1, the v5
/// challenge/salt SHA-256 handshake when a password is set, subscribing with the channel's event
/// mask) → Identified (op 2). Requests are op 6/8 with awaited correlated responses (op 7/9);
/// inbound events (op 5) publish <see cref="ObsEventReceivedEvent"/> for the trigger surface. A
/// dropped socket fails all in-flight requests, records <c>LastError</c> on the row, and the keeper
/// (or the next send) re-dials.
/// </summary>
public sealed class DirectObsTransport : IObsTransport, IAsyncDisposable, IDisposable
{
    internal static readonly TimeSpan DialTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);
    private static readonly JsonSerializerOptions WireJson = new(JsonSerializerDefaults.Web);

    private readonly IObsSocketFactory _socketFactory;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IEventBus _eventBus;
    private readonly TimeProvider _clock;
    private readonly ILogger<DirectObsTransport> _logger;

    // The receive loop must stay free to read the answer to what an event's handler asks OBS.
    private readonly OrderedWork _events;
    private readonly DetachedWork _detached;

    private readonly ConcurrentDictionary<Guid, ObsSession> _sessions = new();
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _connectGates = new();
    private volatile bool _disposing;

    public DirectObsTransport(
        IObsSocketFactory socketFactory,
        IServiceScopeFactory scopeFactory,
        IEventBus eventBus,
        TimeProvider clock,
        DetachedWork detached,
        ILogger<DirectObsTransport> logger
    )
    {
        _detached = detached;
        _socketFactory = socketFactory;
        _scopeFactory = scopeFactory;
        _eventBus = eventBus;
        _clock = clock;
        _logger = logger;
        _events = new(logger, detached);
    }

    private sealed class ObsSession : IAsyncDisposable
    {
        public required IObsSocket Socket { get; init; }
        public required Task ReceiveLoop { get; set; }
        public ConcurrentDictionary<string, TaskCompletionSource<JsonElement>> Pending { get; } =
            new();

        public ValueTask DisposeAsync() => Socket.DisposeAsync();
    }

    public async Task<Result<ObsResponse>> SendAsync(
        Guid broadcasterId,
        Guid commandId,
        ObsRequest request,
        CancellationToken ct = default
    )
    {
        Result<ObsSession> session = await GetOrConnectAsync(broadcasterId, ct);
        if (session.IsFailure)
            return Result.Failure<ObsResponse>(session.ErrorMessage!, session.ErrorCode!);

        string requestId = commandId.ToString();
        string frame = JsonSerializer.Serialize(
            new
            {
                op = 6,
                d = new
                {
                    requestType = request.RequestType,
                    requestId,
                    requestData = request.RequestData,
                },
            },
            WireJson
        );

        Result<JsonElement> reply = await RoundTripAsync(
            broadcasterId,
            session.Value,
            requestId,
            frame,
            ct
        );
        if (reply.IsFailure)
            return Result.Failure<ObsResponse>(reply.ErrorMessage!, reply.ErrorCode!);
        return Result.Success(ParseRequestResponse(reply.Value));
    }

    public async Task<Result<IReadOnlyList<ObsResponse>>> SendBatchAsync(
        Guid broadcasterId,
        Guid commandId,
        ObsRequestBatch batch,
        CancellationToken ct = default
    )
    {
        Result<ObsSession> session = await GetOrConnectAsync(broadcasterId, ct);
        if (session.IsFailure)
            return Result.Failure<IReadOnlyList<ObsResponse>>(
                session.ErrorMessage!,
                session.ErrorCode!
            );

        return await SendBatchOnSessionAsync(broadcasterId, session.Value, commandId, batch, ct);
    }

    private async Task<Result<IReadOnlyList<ObsResponse>>> SendBatchOnSessionAsync(
        Guid broadcasterId,
        ObsSession session,
        Guid commandId,
        ObsRequestBatch batch,
        CancellationToken ct
    )
    {
        string requestId = commandId.ToString();
        string frame = JsonSerializer.Serialize(
            new
            {
                op = 8,
                d = new
                {
                    requestId,
                    haltOnFailure = batch.HaltOnFailure,
                    executionType = (int)batch.Execution,
                    requests = batch
                        .Requests.Select(r => new
                        {
                            requestType = r.RequestType,
                            requestData = r.RequestData,
                        })
                        .ToArray(),
                },
            },
            WireJson
        );

        Result<JsonElement> reply = await RoundTripAsync(
            broadcasterId,
            session,
            requestId,
            frame,
            ct
        );
        if (reply.IsFailure)
            return Result.Failure<IReadOnlyList<ObsResponse>>(
                reply.ErrorMessage!,
                reply.ErrorCode!
            );

        List<ObsResponse> results = [];
        if (
            reply.Value.TryGetProperty("results", out JsonElement resultsEl)
            && resultsEl.ValueKind == JsonValueKind.Array
        )
        {
            foreach (JsonElement item in resultsEl.EnumerateArray())
                results.Add(ParseRequestResponse(item));
        }
        return Result.Success<IReadOnlyList<ObsResponse>>(results);
    }

    /// <summary>Sends one frame and awaits its correlated op 7/9 reply (or times out / fails on drop).</summary>
    /// <summary>True while an identified OBS session for the channel is live.</summary>
    public bool IsConnected(Guid broadcasterId) => _sessions.ContainsKey(broadcasterId);

    /// <summary>Dials and identifies the channel's OBS when no session is live, so events flow before any command.</summary>
    public async Task<Result> ConnectAsync(Guid broadcasterId, CancellationToken ct = default)
    {
        Result<ObsSession> session = await GetOrConnectAsync(broadcasterId, ct);
        return session.IsSuccess switch
        {
            true => Result.Success(),
            false => Result.Failure(session.ErrorMessage!, session.ErrorCode!),
        };
    }

    /// <summary>Closes the channel's session. Save the row as off first: a dial that waits then finds it off.</summary>
    public async Task CloseAsync(Guid broadcasterId, CancellationToken ct = default)
    {
        SemaphoreSlim gate = _connectGates.GetOrAdd(broadcasterId, _ => new(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            if (_sessions.TryGetValue(broadcasterId, out ObsSession? session))
                await DropSessionAsync(broadcasterId, session, "switched off");
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<Result<JsonElement>> RoundTripAsync(
        Guid broadcasterId,
        ObsSession session,
        string requestId,
        string frame,
        CancellationToken ct
    )
    {
        TaskCompletionSource<JsonElement> tcs = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        session.Pending[requestId] = tcs;
        try
        {
            await session.Socket.SendAsync(frame, ct);
            JsonElement reply = await tcs.Task.WaitAsync(RequestTimeout, _clock, ct);
            return Result.Success(reply);
        }
        catch (TimeoutException)
        {
            return Result.Failure<JsonElement>(
                "OBS did not answer within the request timeout.",
                "OBS_TIMEOUT"
            );
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            await DropSessionAsync(broadcasterId, session, ex.Message);
            return Result.Failure<JsonElement>(
                "The OBS connection dropped mid-request.",
                "OBS_NOT_CONNECTED"
            );
        }
        finally
        {
            session.Pending.TryRemove(requestId, out _);
        }
    }

    private static ObsResponse ParseRequestResponse(JsonElement d)
    {
        bool ok = false;
        string? error = null;
        if (d.TryGetProperty("requestStatus", out JsonElement status))
        {
            ok = status.TryGetProperty("result", out JsonElement resultEl) && resultEl.GetBoolean();
            if (!ok && status.TryGetProperty("comment", out JsonElement commentEl))
                error = commentEl.GetString();
            if (!ok && error is null && status.TryGetProperty("code", out JsonElement codeEl))
                error = $"OBS request failed (code {codeEl.GetInt32()}).";
        }

        Dictionary<string, object?>? data = null;
        if (
            d.TryGetProperty("responseData", out JsonElement dataEl)
            && dataEl.ValueKind == JsonValueKind.Object
        )
        {
            data = new();
            foreach (JsonProperty property in dataEl.EnumerateObject())
                data[property.Name] = property.Value.ValueKind switch
                {
                    JsonValueKind.String => property.Value.GetString(),
                    JsonValueKind.Number => property.Value.GetDouble(),
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    JsonValueKind.Null => null,
                    _ => property.Value.GetRawText(),
                };
        }

        return new(ok, data, error);
    }

    private async Task<Result<ObsSession>> GetOrConnectAsync(
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        if (_sessions.TryGetValue(broadcasterId, out ObsSession? live))
            return Result.Success(live);

        SemaphoreSlim gate = _connectGates.GetOrAdd(broadcasterId, _ => new(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            if (_sessions.TryGetValue(broadcasterId, out ObsSession? raced))
                return Result.Success(raced);

            using IServiceScope scope = _scopeFactory.CreateScope();
            IApplicationDbContext db =
                scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            ObsConnection? config = await db.ObsConnections.FirstOrDefaultAsync(
                c => c.BroadcasterId == broadcasterId,
                ct
            );
            if (config is null || !config.IsEnabled)
                return Result.Failure<ObsSession>(
                    "OBS control is not enabled for this channel.",
                    "OBS_DISABLED"
                );
            if (config.Mode != "direct")
                return Result.Failure<ObsSession>(
                    "This channel's OBS connection runs in bridge mode.",
                    "OBS_WRONG_MODE"
                );

            string? password = await scope
                .ServiceProvider.GetRequiredService<IObsConnectionService>()
                .GetPasswordForTransportAsync(broadcasterId, ct);

            // The dial has its own limit, so a silent host is told apart from a caller that gave up.
            using CancellationTokenSource limit = new(DialTimeout, _clock);
            using CancellationTokenSource dial = CancellationTokenSource.CreateLinkedTokenSource(
                ct,
                limit.Token
            );
            try
            {
                ObsSession session = await ConnectAndIdentifyAsync(
                    broadcasterId,
                    config,
                    password,
                    dial.Token
                );
                _sessions[broadcasterId] = session;
                config.LastConnectedAt = _clock.GetUtcNow().UtcDateTime;
                config.LastError = null;
                await db.SaveChangesAsync(ct);

                // Detached, never awaited: this probe holds the SAME per-broadcaster connect gate this
                // method is running under, so awaiting it inline would make every connect (and therefore
                // the very first real command after it) wait on an extra OBS round-trip — one that, unlike
                // every other request here, has no caller demanding an answer. "Best-effort" has to mean
                // it can never slow down or block real traffic, not just that its own failure is swallowed.
                _ = _detached.Run(async stopping =>
                {
                    try
                    {
                        await PublishCurrentStateAsync(broadcasterId, session, stopping);
                    }
                    catch (Exception ex) when (!stopping.IsCancellationRequested)
                    {
                        _logger.LogDebug(
                            ex,
                            "OBS current-state probe failed for channel {Channel}.",
                            broadcasterId
                        );
                    }
                });

                return Result.Success(session);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.LogWarning(
                    ex,
                    "OBS direct connect failed for channel {Channel}.",
                    broadcasterId
                );
                bool refused = NonPublicAddressException.IsCauseOf(ex);
                // Only the first failure is announced: an open page reads again, that read dials, and a
                // second announcement would repeat this for as long as the page stays open.
                bool firstFailure = config.LastError is null;
                config.LastError = ex switch
                {
                    _ when refused => DirectLinkAddress.Reason("OBS"),
                    OperationCanceledException => "OBS did not answer in time.",
                    _ => Truncate(ex.Message, 300),
                };
                await db.SaveChangesAsync(CancellationToken.None);
                if (firstFailure)
                    AnnounceLost(broadcasterId);
                if (refused)
                    return Result.Failure<ObsSession>(
                        config.LastError,
                        DirectLinkAddress.ObsRefusedCode
                    );
                return Result.Failure<ObsSession>(
                    "Could not connect to OBS at the configured endpoint.",
                    "OBS_NOT_CONNECTED"
                );
            }
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Right after the Identify handshake succeeds, actively asks OBS for its REAL current stream/record
    /// status and publishes <see cref="ObsConnectionEstablishedEvent"/> — otherwise a session already
    /// live/recording when the bot (re)connects stays invisible on the dashboard until the next actual
    /// start/stop transition, since OBS-WS never replays a state-change event for history that predates
    /// the connection. Best-effort: a failed probe here never fails the connect itself.
    /// </summary>
    private async Task PublishCurrentStateAsync(
        Guid broadcasterId,
        ObsSession session,
        CancellationToken ct
    )
    {
        // Bound to the session it was started for: if that session drops first, the probe fails
        // instead of dialing a brand-new connection behind the keeper's back.
        Result<IReadOnlyList<ObsResponse>> batch = await SendBatchOnSessionAsync(
            broadcasterId,
            session,
            Guid.CreateVersion7(),
            new([new("GetStreamStatus", null), new("GetRecordStatus", null)]),
            ct
        );
        if (batch.IsFailure)
            return;

        // Only publish when OBS actually answered both probes — never assert a false "not live" from
        // a request OBS itself rejected or didn't answer.
        ObsResponse? streamStatus = batch.Value.ElementAtOrDefault(0);
        ObsResponse? recordStatus = batch.Value.ElementAtOrDefault(1);
        if (streamStatus is not { Ok: true } || recordStatus is not { Ok: true })
            return;

        await _eventBus.PublishAsync(
            new ObsConnectionEstablishedEvent
            {
                BroadcasterId = broadcasterId,
                OccurredAt = _clock.GetUtcNow(),
                Streaming = GetBool(streamStatus, "outputActive"),
                Recording = GetBool(recordStatus, "outputActive"),
            },
            ct
        );
    }

    private static bool GetBool(ObsResponse? response, string key) =>
        response?.ResponseData?.GetValueOrDefault(key) is bool and true;

    /// <summary>The address a direct link dials; the save checks this same text.</summary>
    internal static string Endpoint(string? host, int? port) =>
        $"ws://{host ?? ObsConnectionDefaults.Host}:{port ?? ObsConnectionDefaults.Port}";

    private async Task<ObsSession> ConnectAndIdentifyAsync(
        Guid broadcasterId,
        ObsConnection config,
        string? password,
        CancellationToken ct
    )
    {
        Uri uri = new(Endpoint(config.Host, config.Port));
        IObsSocket socket = await _socketFactory.ConnectAsync(uri, ct);
        try
        {
            await IdentifyAsync(socket, config.EventSubscriptionsMask, password, ct);
        }
        catch (Exception)
        {
            await socket.DisposeAsync();
            throw;
        }

        ObsSession session = new() { Socket = socket, ReceiveLoop = Task.CompletedTask };
        session.ReceiveLoop = Task.Run(
            () => ReceiveLoopAsync(broadcasterId, session),
            CancellationToken.None
        );
        return session;
    }

    private static async Task IdentifyAsync(
        IObsSocket socket,
        int eventSubscriptionsMask,
        string? password,
        CancellationToken ct
    )
    {
        string? helloFrame = await socket.ReceiveTextAsync(ct);
        if (helloFrame is null)
            throw new InvalidOperationException("OBS closed the socket before Hello.");
        using JsonDocument hello = JsonDocument.Parse(helloFrame);
        JsonElement helloData = hello.RootElement.GetProperty("d");

        string? authentication = null;
        if (helloData.TryGetProperty("authentication", out JsonElement authEl))
        {
            if (string.IsNullOrEmpty(password))
                throw new InvalidOperationException(
                    "OBS requires a password but none is configured."
                );
            string challenge = authEl.GetProperty("challenge").GetString()!;
            string salt = authEl.GetProperty("salt").GetString()!;
            authentication = ComputeAuthentication(password, salt, challenge);
        }

        string identify = JsonSerializer.Serialize(
            new
            {
                op = 1,
                d = new
                {
                    rpcVersion = 1,
                    authentication,
                    eventSubscriptions = eventSubscriptionsMask,
                },
            },
            WireJson
        );
        await socket.SendAsync(identify, ct);

        string? identifiedFrame = await socket.ReceiveTextAsync(ct);
        if (identifiedFrame is null)
            throw new InvalidOperationException(
                "OBS closed the socket during Identify (wrong password?)."
            );
        using JsonDocument identified = JsonDocument.Parse(identifiedFrame);
        if (identified.RootElement.GetProperty("op").GetInt32() != 2)
            throw new InvalidOperationException("OBS rejected the Identify handshake.");
    }

    /// <summary>The v5 handshake: base64(sha256(base64(sha256(password + salt)) + challenge)) — binary SHA-256 (D7).</summary>
    public static string ComputeAuthentication(string password, string salt, string challenge)
    {
        string secret = Convert.ToBase64String(
            SHA256.HashData(Encoding.UTF8.GetBytes(password + salt))
        );
        return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(secret + challenge)));
    }

    private async Task ReceiveLoopAsync(Guid broadcasterId, ObsSession session)
    {
        try
        {
            string? frame;
            while (
                (frame = await session.Socket.ReceiveTextAsync(CancellationToken.None)) is not null
            )
            {
                using JsonDocument doc = JsonDocument.Parse(frame);
                int op = doc.RootElement.GetProperty("op").GetInt32();
                JsonElement d = doc.RootElement.GetProperty("d");
                switch (op)
                {
                    case 7 or 9:
                        string? requestId = d.TryGetProperty(
                            "requestId",
                            out JsonElement idEl
                        ) switch
                        {
                            true => idEl.GetString(),
                            false => null,
                        };
                        if (
                            requestId is not null
                            && session.Pending.TryGetValue(
                                requestId,
                                out TaskCompletionSource<JsonElement>? tcs
                            )
                        )
                            tcs.TrySetResult(d.Clone());
                        break;
                    case 5:
                        string eventType = d.GetProperty("eventType").GetString() ?? "";
                        string dataJson = d.TryGetProperty(
                            "eventData",
                            out JsonElement eventData
                        ) switch
                        {
                            true => eventData.GetRawText(),
                            false => "{}",
                        };
                        ObsEventReceivedEvent received = new()
                        {
                            BroadcasterId = broadcasterId,
                            OccurredAt = _clock.GetUtcNow(),
                            ObsEventType = eventType,
                            DataJson = dataJson,
                        };
                        _events.Enqueue(
                            broadcasterId.ToString(),
                            () => _eventBus.PublishAsync(received)
                        );
                        break;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "OBS receive loop faulted for channel {Channel}.",
                broadcasterId
            );
        }
        finally
        {
            await DropSessionAsync(broadcasterId, session, "connection closed");
        }
    }

    /// <summary>Drops this exact session; a newer session already redialed under the same channel stays.</summary>
    private async Task DropSessionAsync(Guid broadcasterId, ObsSession session, string reason)
    {
        if (!_sessions.TryRemove(KeyValuePair.Create(broadcasterId, session)))
            return;
        foreach (TaskCompletionSource<JsonElement> pending in session.Pending.Values)
            pending.TrySetException(new InvalidOperationException("OBS connection dropped."));
        session.Pending.Clear();
        await session.DisposeAsync();
        _logger.LogInformation(
            "OBS direct connection for {Channel} dropped: {Reason}.",
            broadcasterId,
            reason
        );
        if (!_disposing)
            AnnounceLost(broadcasterId);
    }

    private void AnnounceLost(Guid broadcasterId)
    {
        ObsConnectionLostEvent lost = new()
        {
            BroadcasterId = broadcasterId,
            OccurredAt = _clock.GetUtcNow(),
        };
        _events.Enqueue(broadcasterId.ToString(), () => _eventBus.PublishAsync(lost));
    }

    public async ValueTask DisposeAsync()
    {
        _disposing = true; // the bot stops, OBS did not close
        foreach (KeyValuePair<Guid, ObsSession> entry in _sessions.ToList())
            await DropSessionAsync(entry.Key, entry.Value, "shutdown");
    }

    /// <summary>Sync bridge for containers disposed synchronously (tests); production uses DisposeAsync.</summary>
    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max];
}
