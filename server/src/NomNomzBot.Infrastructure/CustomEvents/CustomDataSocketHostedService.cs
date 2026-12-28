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

using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.CustomEvents.Services;
using NomNomzBot.Domain.CustomEvents.Entities;
using NomNomzBot.Domain.CustomEvents.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.CustomEvents.Sockets;
using NomNomzBot.Infrastructure.Sandbox;

namespace NomNomzBot.Infrastructure.CustomEvents;

/// <summary>
/// The <c>socket</c> ingress runner (custom-events.md D2, the <c>supporter-events.md</c> hosted-service pattern):
/// one long-lived <see cref="System.Net.WebSockets.ClientWebSocket"/> per enabled <c>socket</c>-kind
/// <see cref="CustomDataSource"/> (Pulsoid/HypeRate heart-rate and any hand-rolled WS source). A ~30 s reconcile
/// tick opens connections for newly-enabled sources, drops connections whose source was disabled/deleted or whose
/// host left the channel's approved hosts, and restarts one whose endpoint or sealed secret changed. Each
/// connection resolves the source's decrypted auth, applies it the way the preset dictates (Pulsoid/HypeRate:
/// a <c>?…token=</c> query parameter appended to the endpoint), and streams inbound text frames straight to the single <see cref="ICustomDataIngestService"/> path
/// (JSONPath extraction, event publish, cache, <c>LastReceivedAt</c> stamp). A dropped stream reconnects with
/// exponential backoff (5 s → 60 s); a per-connection fault never tears down the service or the other
/// connections. Runs on one instance per cluster: the <see cref="IRunOnceGuard"/> lease is held across ticks and
/// re-tried while another instance owns it. Why a connection does not work is stored on the source
/// (<see cref="CustomDataSocketHealth"/>), and only when that reason changes.
/// <para>
/// SECURITY — the host must be switched on in the channel's approved hosts, asked at every reconcile and before
/// every connect. A non-<c>wss</c> endpoint is rejected without a connect, the transport refuses a non-public
/// address at the dial, and each frame is capped at 64 KB there (mirrors ingest).
/// </para>
/// </summary>
internal sealed class CustomDataSocketHostedService : BackgroundService, IAsyncDisposable
{
    private static readonly TimeSpan ReconcileInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LeaseTtl = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan BackoffFloor = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan BackoffCeiling = TimeSpan.FromSeconds(60);

    private static readonly TimeSpan OpenDeadline = TimeSpan.FromSeconds(30);

    /// <summary>How long a connection without messages must stay open before it counts as working.</summary>
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(3);

    /// <summary>
    /// How much longer a quiet connection must stay open before it ends an error about a server that keeps
    /// closing. Longer than <see cref="BackoffCeiling"/>, so it is a wait of its own.
    /// </summary>
    private static readonly TimeSpan SteadyTime = TimeSpan.FromMinutes(2);

    private const string SecretProvider = "customdata";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ICustomDataSocketFrameSource _frames;
    private readonly TimeProvider _clock;
    private readonly ILogger<CustomDataSocketHostedService> _logger;
    private readonly Dictionary<string, CustomDataSocketProtocol?> _protocols;

    private readonly Dictionary<Guid, Runner> _runners = new();
    private IAsyncDisposable? _lease;

    public CustomDataSocketHostedService(
        IServiceScopeFactory scopeFactory,
        ICustomDataSocketFrameSource frames,
        IEnumerable<ICustomDataSourcePreset> presets,
        TimeProvider clock,
        ILogger<CustomDataSocketHostedService> logger
    )
    {
        _scopeFactory = scopeFactory;
        _frames = frames;
        _clock = clock;
        _logger = logger;
        _protocols = presets.ToDictionary(
            preset => preset.Key,
            preset => preset.Template.Socket,
            StringComparer.OrdinalIgnoreCase
        );
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer timer = new(ReconcileInterval, _clock);
        try
        {
            do
            {
                try
                {
                    await ReconcileOnceAsync(stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    _logger.LogError(ex, "Custom data socket reconcile failed");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Host shutdown — runners stop below via their linked tokens.
        }
        finally
        {
            await StopAllRunnersAsync();

            // Z4 (zero-downtime deploys): release the singleton lease here, DURING StopAsync's shutdown
            // sequence -- not in DisposeAsync, which the DI container only runs after the FULL host
            // teardown (past the drain window). Releasing here lets a second, already-started instance
            // pick up "customdata-socket" within seconds of this one stopping.
            if (_lease is not null)
            {
                await _lease.DisposeAsync();
                _lease = null;
            }
        }
    }

    // Internal (not private) so tests can drive a single deterministic reconcile —
    // InternalsVisibleTo(NomNomzBot.Infrastructure.Tests) is already wired for exactly this seam.
    internal async Task ReconcileOnceAsync(CancellationToken ct)
    {
        await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();

        // The lease is held across ticks: sockets are long-lived, so ownership must be too. While another
        // instance holds it, this one keeps no runners and just re-tries next tick.
        if (_lease is null)
        {
            IRunOnceGuard guard = scope.ServiceProvider.GetRequiredService<IRunOnceGuard>();
            _lease = await guard.TryAcquireAsync("customdata-socket", LeaseTtl, ct);
            if (_lease is null)
                return;
        }

        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        ITokenProtector protector = scope.ServiceProvider.GetRequiredService<ITokenProtector>();

        List<CustomDataSource> enabled = await db
            .CustomDataSources.Where(s =>
                s.IsEnabled && s.SourceKind == "socket" && s.DeletedAt == null
            )
            .ToListAsync(ct);

        List<CustomDataSource> reasonChanged = [];
        List<CustomDataSource> approved = await KeepApprovedAsync(db, enabled, reasonChanged, ct);

        // Stop runners whose source disappeared, was disabled, lost its host, or changed its endpoint/credential.
        Dictionary<Guid, CustomDataSource> byId = approved.ToDictionary(s => s.Id);
        foreach ((Guid id, Runner runner) in _runners.ToList())
        {
            bool keep =
                byId.TryGetValue(id, out CustomDataSource? current)
                && string.Equals(
                    ConnectFingerprint(current),
                    runner.Fingerprint,
                    StringComparison.Ordinal
                );
            if (keep)
            {
                runner.Health.Seen(current!.LastError);
                continue;
            }
            await StopRunnerAsync(id, runner);
        }

        // Saved after the stops, so a failed save never keeps a refused connection open.
        IEventBus eventBus = scope.ServiceProvider.GetRequiredService<IEventBus>();
        await SaveReasonsAsync(db, eventBus, reasonChanged, ct);
        List<CustomDataSource> unusable = [];

        // Start a runner for each approved source with a usable wss endpoint + resolvable auth.
        foreach (CustomDataSource source in approved)
        {
            if (_runners.ContainsKey(source.Id))
                continue;

            string? secret = source.AuthSecretCipher switch
            {
                null => null,
                string cipher => await protector.TryUnprotectAsync(
                    cipher,
                    new(source.BroadcasterId.ToString(), SecretProvider, source.Id.ToString()),
                    ct
                ),
            };

            if (source.AuthSecretCipher is not null && string.IsNullOrWhiteSpace(secret))
            {
                _logger.LogWarning(
                    "Custom data socket '{Source}' on channel {Channel} has an unresolvable sealed secret — skipped.",
                    source.Name,
                    source.BroadcasterId
                );
                NoteUnusable(source, CustomDataFeedFailure.SecretUnreadable, unusable);
                continue;
            }

            CustomDataSocketDial? dial = BuildDial(source, secret);
            if (dial is null)
            {
                _logger.LogWarning(
                    "Custom data socket '{Source}' on channel {Channel} has no usable wss:// endpoint — skipped.",
                    source.Name,
                    source.BroadcasterId
                );
                NoteUnusable(source, CustomDataFeedFailure.NoAddress, unusable);
                continue;
            }

            Guid broadcasterId = source.BroadcasterId;
            Guid sourceId = source.Id;
            string sourceName = source.Name;
            CustomDataSocketHealth health = new(source.LastError);
            CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            Runner runner = new(
                ConnectFingerprint(source),
                health,
                cts,
                Task.Run(
                    () =>
                        RunConnectionAsync(
                            broadcasterId,
                            sourceId,
                            sourceName,
                            dial,
                            health,
                            cts.Token
                        ),
                    CancellationToken.None
                )
            );
            _runners[source.Id] = runner;
            _logger.LogInformation(
                "Custom data socket runner started for '{Source}' on channel {Channel}.",
                sourceName,
                broadcasterId
            );
        }

        await SaveReasonsAsync(db, eventBus, unusable, ct);
    }

    /// <summary>A source no runner can start for keeps why; the same reason is written only once.</summary>
    private static void NoteUnusable(
        CustomDataSource source,
        string reason,
        List<CustomDataSource> reasonChanged
    )
    {
        if (source.LastError == reason)
            return;

        source.LastError = reason;
        reasonChanged.Add(source);
    }

    /// <summary>Saves the pending changes and tells the feed page about each source whose reason changed.</summary>
    private static async Task SaveReasonsAsync(
        IApplicationDbContext db,
        IEventBus eventBus,
        List<CustomDataSource> reasonChanged,
        CancellationToken ct
    )
    {
        await db.SaveChangesAsync(ct);
        foreach (CustomDataSource source in reasonChanged)
            await PublishUpdatedAsync(eventBus, source, ct);
    }

    /// <summary>
    /// The sources whose host may get traffic now. A refused one stores the refusal; an approved one loses an old
    /// refusal, and keeps the reason its connection stored.
    /// </summary>
    private static async Task<List<CustomDataSource>> KeepApprovedAsync(
        IApplicationDbContext db,
        List<CustomDataSource> enabled,
        List<CustomDataSource> reasonChanged,
        CancellationToken ct
    )
    {
        List<CustomDataSource> approved = [];
        foreach (CustomDataSource source in enabled)
        {
            // Without a usable endpoint there is no host to ask about; the start loop reports that source.
            if (BuildConnectUri(source, secret: null) is { } endpoint)
            {
                Result<Guid> approvedHost = await EgressHostAllowlist.CheckAsync(
                    db,
                    source.BroadcasterId,
                    endpoint.Host,
                    ct
                );
                bool wasRefused =
                    CustomDataFeedFailure.Describe(source.LastError)?.Kind == "not_allowed";
                string? reason = approvedHost.IsFailure switch
                {
                    true => approvedHost.ErrorMessage,
                    false when wasRefused => null,
                    false => source.LastError,
                };
                if (reason != source.LastError)
                {
                    source.LastError = reason;
                    reasonChanged.Add(source);
                }
                if (approvedHost.IsFailure)
                    continue;
            }
            approved.Add(source);
        }
        return approved;
    }

    /// <summary>Asked before every connect: a reconnect can fall between two reconciles.</summary>
    private async Task<bool> MayConnectAsync(
        Guid broadcasterId,
        string sourceName,
        Uri endpoint,
        CancellationToken ct
    )
    {
        await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        Result<Guid> approvedHost = await EgressHostAllowlist.CheckAsync(
            db,
            broadcasterId,
            endpoint.Host,
            ct
        );
        if (approvedHost.IsFailure)
            _logger.LogWarning(
                "Custom data socket '{Source}' on channel {Channel} not connected: {Reason}",
                sourceName,
                broadcasterId,
                approvedHost.ErrorMessage
            );
        return approvedHost.IsSuccess;
    }

    /// <summary>
    /// A stable identity for what the runner connected with — the preset, the endpoint and the sealed cipher. A
    /// change to any (the streamer re-pointed or re-keyed the source) restarts the runner on the next reconcile.
    /// </summary>
    private static string ConnectFingerprint(CustomDataSource source) =>
        source.PresetKey + $"{source.EndpointUrl} {source.AuthSecretCipher}";

    /// <summary>The address plus what the source's preset says on it; null when either is unusable.</summary>
    private CustomDataSocketDial? BuildDial(CustomDataSource source, string? secret) =>
        BuildConnectUri(source, secret) switch
        {
            { } endpoint => CustomDataSocketDial.For(
                endpoint,
                _protocols.GetValueOrDefault(source.PresetKey ?? string.Empty)
            ),
            null => null,
        };

    /// <summary>
    /// Builds the connect URI, applying the decrypted secret the way the socket presets dictate — a query-param
    /// token appended to the endpoint (Pulsoid <c>?access_token=</c>, HypeRate <c>?token=</c>). Returns null when
    /// the source has no endpoint, the result is not an absolute URI, or the scheme is not <c>wss</c> (the
    /// security boundary — plaintext <c>ws://</c> and every non-socket scheme are rejected without a connect).
    /// </summary>
    private static Uri? BuildConnectUri(CustomDataSource source, string? secret)
    {
        if (string.IsNullOrWhiteSpace(source.EndpointUrl))
            return null;

        string url = secret switch
        {
            null or "" => source.EndpointUrl,
            _ => source.EndpointUrl + Uri.EscapeDataString(secret),
        };

        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
            return null;
        if (!string.Equals(uri.Scheme, "wss", StringComparison.OrdinalIgnoreCase))
            return null;
        return uri;
    }

    /// <summary>One source's receive loop: stream → ingest, reconnecting with backoff on any drop.</summary>
    private async Task RunConnectionAsync(
        Guid broadcasterId,
        Guid sourceId,
        string sourceName,
        CustomDataSocketDial dial,
        CustomDataSocketHealth health,
        CancellationToken ct
    )
    {
        TimeSpan backoff = BackoffFloor;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (await MayConnectAsync(broadcasterId, sourceName, dial.Endpoint, ct))
                {
                    await using ICustomDataSocketConnection connection = await OpenAsync(
                        broadcasterId,
                        sourceId,
                        sourceName,
                        dial.Endpoint,
                        health,
                        ct
                    );
                    using CancellationTokenSource open =
                        CancellationTokenSource.CreateLinkedTokenSource(ct);
                    Task heartbeats = Task.CompletedTask;
                    try
                    {
                        if (dial.OpeningMessage is { } opening)
                            await connection.SendAsync(opening, ct);
                        heartbeats = dial.SendHeartbeatsAsync(connection, _clock, open.Token);
                        await foreach (
                            string? frame in ReadAsync(
                                connection,
                                health,
                                broadcasterId,
                                sourceId,
                                ct
                            )
                        )
                        {
                            // A live frame proves the stream healthy — reset the backoff.
                            backoff = BackoffFloor;
                            if (frame is not null && dial.IsData(frame))
                                await IngestAsync(broadcasterId, sourceId, sourceName, frame, ct);
                            health.Received(
                                await IsReadableAsync(broadcasterId, sourceId, frame, ct)
                            );
                            await StoreReasonAsync(broadcasterId, sourceId, health, ct);
                        }
                        // Peer closed cleanly — treat like a drop and reconnect after the floor delay.
                    }
                    finally
                    {
                        await open.CancelAsync();
                        await heartbeats;
                        if (!ct.IsCancellationRequested)
                        {
                            health.Closed();
                            await StoreReasonAsync(broadcasterId, sourceId, health, ct);
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Only the type: the message of a connect fault can hold the full address, secret and all.
                _logger.LogWarning(
                    "Custom data socket '{Source}' on channel {Channel} dropped ({Fault}) — reconnecting in {Backoff}.",
                    sourceName,
                    broadcasterId,
                    ex.GetType().Name,
                    backoff
                );
            }

            try
            {
                await Task.Delay(backoff, _clock, ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            backoff = TimeSpan.FromTicks(Math.Min(backoff.Ticks * 2, BackoffCeiling.Ticks));
        }
    }

    private async Task<ICustomDataSocketConnection> OpenAsync(
        Guid broadcasterId,
        Guid sourceId,
        string sourceName,
        Uri endpoint,
        CustomDataSocketHealth health,
        CancellationToken ct
    )
    {
        try
        {
            // A server can take the connection and never answer; without a deadline the feed waits forever.
            using CancellationTokenSource deadline = new(OpenDeadline, _clock);
            using CancellationTokenSource opening = CancellationTokenSource.CreateLinkedTokenSource(
                ct,
                deadline.Token
            );
            ICustomDataSocketConnection connection = await _frames.OpenAsync(
                endpoint,
                opening.Token
            );
            health.Opened();
            return connection;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning(
                "Custom data socket '{Source}' on channel {Channel} could not connect.",
                sourceName,
                broadcasterId
            );
            health.NotOpened();
            await StoreReasonAsync(broadcasterId, sourceId, health, ct);
            throw;
        }
    }

    /// <summary>The connection's messages; one that stays quiet past the settle time counts as working.</summary>
    private async IAsyncEnumerable<string?> ReadAsync(
        ICustomDataSocketConnection connection,
        CustomDataSocketHealth health,
        Guid broadcasterId,
        Guid sourceId,
        [EnumeratorCancellation] CancellationToken ct
    )
    {
        await using IAsyncEnumerator<string?> frames = connection
            .ReceiveAsync(ct)
            .GetAsyncEnumerator(ct);
        Task<bool> next = frames.MoveNextAsync().AsTask();

        if (await OutlastsAsync(next, SettleTime, ct))
        {
            health.StayedOpen();
            await StoreReasonAsync(broadcasterId, sourceId, health, ct);

            if (await OutlastsAsync(next, SteadyTime, ct))
            {
                health.StayedSteady();
                await StoreReasonAsync(broadcasterId, sourceId, health, ct);
            }
        }

        while (await next)
        {
            yield return frames.Current;
            next = frames.MoveNextAsync().AsTask();
        }
    }

    /// <summary>True when <paramref name="time"/> passes before the next message or the end.</summary>
    private async Task<bool> OutlastsAsync(Task next, TimeSpan time, CancellationToken ct)
    {
        using CancellationTokenSource waiting = CancellationTokenSource.CreateLinkedTokenSource(ct);
        Task wait = Task.Delay(time, _clock, waiting.Token);
        bool outlasted = await Task.WhenAny(next, wait) == wait && wait.IsCompletedSuccessfully;
        await waiting.CancelAsync();
        return outlasted;
    }

    /// <summary>A message is unreadable when it is no JSON object while the feed maps fields out of it.</summary>
    private async Task<bool> IsReadableAsync(
        Guid broadcasterId,
        Guid sourceId,
        string? frame,
        CancellationToken ct
    )
    {
        if (frame is null)
            return false;
        if (CustomDataPayload.ReadObject(frame) is not null)
            return true;

        await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        string? fieldMapJson = await db
            .CustomDataSources.Where(s => s.BroadcasterId == broadcasterId && s.Id == sourceId)
            .Select(s => s.FieldMapJson)
            .FirstOrDefaultAsync(ct);
        return fieldMapJson is null
            || CustomDataPayload.ReadFieldMap(fieldMapJson) is not { Count: > 0 };
    }

    /// <summary>Writes the reason when it changed. A failed write is tried again at the next change of state.</summary>
    private async Task StoreReasonAsync(
        Guid broadcasterId,
        Guid sourceId,
        CustomDataSocketHealth health,
        CancellationToken ct
    )
    {
        if (!health.NeedsWrite)
            return;

        try
        {
            await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
            IApplicationDbContext db =
                scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            CustomDataSource? source = await db.CustomDataSources.FirstOrDefaultAsync(
                s => s.BroadcasterId == broadcasterId && s.Id == sourceId && s.DeletedAt == null,
                ct
            );
            if (source is not null && source.LastError != health.Reason)
            {
                source.LastError = health.Reason;
                await db.SaveChangesAsync(ct);
                await PublishUpdatedAsync(
                    scope.ServiceProvider.GetRequiredService<IEventBus>(),
                    source,
                    ct
                );
            }
            health.Written();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // The runner is stopping.
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Custom data socket state of source {Source} on channel {Channel} was not stored.",
                sourceId,
                broadcasterId
            );
        }
    }

    /// <summary>Tells an open feed page to read the source again.</summary>
    private static Task PublishUpdatedAsync(
        IEventBus eventBus,
        CustomDataSource source,
        CancellationToken ct
    ) =>
        eventBus.PublishAsync(
            new CustomDataSourceChangedEvent
            {
                BroadcasterId = source.BroadcasterId,
                SourceName = source.Name,
                Change = "updated",
            },
            ct
        );

    private async Task IngestAsync(
        Guid broadcasterId,
        Guid sourceId,
        string sourceName,
        string frame,
        CancellationToken ct
    )
    {
        try
        {
            await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
            ICustomDataIngestService ingest =
                scope.ServiceProvider.GetRequiredService<ICustomDataIngestService>();
            Result ingested = await ingest.IngestAsync(broadcasterId, sourceId, frame, ct);
            if (ingested.IsFailure)
                _logger.LogWarning(
                    "Custom data socket ingest failed for '{Source}' on channel {Channel}: {Error}",
                    sourceName,
                    broadcasterId,
                    ingested.ErrorMessage
                );
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(
                ex,
                "Custom data socket ingest crashed for '{Source}' on channel {Channel}.",
                sourceName,
                broadcasterId
            );
        }
    }

    private async Task StopRunnerAsync(Guid id, Runner runner)
    {
        _runners.Remove(id);
        await runner.Cts.CancelAsync();
        try
        {
            await runner.Loop;
        }
        catch (OperationCanceledException)
        {
            // Expected — the loop ends by cancellation.
        }
        runner.Cts.Dispose();
    }

    private async Task StopAllRunnersAsync()
    {
        foreach ((Guid id, Runner runner) in _runners.ToList())
            await StopRunnerAsync(id, runner);
    }

    public async ValueTask DisposeAsync()
    {
        await StopAllRunnersAsync();
        if (_lease is not null)
            await _lease.DisposeAsync();
        Dispose();
    }

    /// <summary>A live per-source receive loop + the endpoint/credential identity it started with (restart signal).</summary>
    private sealed record Runner(
        string Fingerprint,
        CustomDataSocketHealth Health,
        CancellationTokenSource Cts,
        Task Loop
    );
}
