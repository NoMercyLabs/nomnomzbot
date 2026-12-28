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
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Hubs.Access;
using NomNomzBot.Api.Hubs.Clients;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Domain.Obs.Entities;
using NomNomzBot.Domain.Obs.Events;
using NomNomzBot.Domain.Vts.Entities;
using NomNomzBot.Infrastructure.Obs.Bridge;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Vts.Transport;

namespace NomNomzBot.Api.Hubs;

/// <summary>
/// The OBS bridge relay (obs-control.md §4/§7): the browser-source bridge INSIDE OBS connects here
/// with the channel's bridge token, matched by its hash (<see cref="Authenticate"/> — the token IS the credential; this
/// hub never accepts a dashboard JWT), registers into the per-channel election, receives
/// <c>ExecuteObsRequest</c> pushes when it is the leader, acks each command by id, and forwards the
/// OBS events it sees as <see cref="ObsEventReceivedEvent"/> for the trigger surface.
/// </summary>
[AllowAnonymous]
public class OBSRelayHub : Hub<IOBSRelayClient>
{
    private const string LinkedKeyItem = "obs-bridge:linked-key";

    private static readonly ConcurrentDictionary<string, Guid> ConnectionChannels = new();
    private static readonly ConcurrentDictionary<string, DateTime> ConnectedAt = new();

    /// <summary>The bridges connected to THIS node: connection id, channel and when each connected.</summary>
    public static IReadOnlyList<(
        string ConnectionId,
        Guid BroadcasterId,
        DateTime ConnectedAt
    )> LiveBridges() =>
        [
            .. ConnectionChannels
                .Where(pair => ConnectedAt.ContainsKey(pair.Key))
                .Select(pair => (pair.Key, pair.Value, ConnectedAt[pair.Key])),
        ];

    private readonly IApplicationDbContext _db;
    private readonly IObsBridgeRegistry _bridges;
    private readonly IObsConnectionService _connections;
    private readonly ObsBridgeCommandBook _commands;
    private readonly ObsBridgeEvents _events;
    private readonly TimeProvider _clock;
    private readonly ILogger<OBSRelayHub> _logger;
    private readonly ObsBridgeConnections _open;

    public OBSRelayHub(
        IApplicationDbContext db,
        IObsBridgeRegistry bridges,
        IObsConnectionService connections,
        ObsBridgeCommandBook commands,
        ObsBridgeEvents events,
        TimeProvider clock,
        ILogger<OBSRelayHub> logger,
        ObsBridgeConnections open
    )
    {
        _open = open;
        _db = db;
        _bridges = bridges;
        _connections = connections;
        _commands = commands;
        _events = events;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// The current bridge page sends its token as the first message (<see cref="Authenticate"/>), so the token
    /// never sits in a URL. The old page put it in the query (<c>?token=</c>); that form still connects until the
    /// row's <see cref="ObsConnection.LegacyBridgeAddressAllowedUntil"/>.
    /// </summary>
    public override async Task OnConnectedAsync()
    {
        string? token = Context.GetHttpContext()?.Request.Query["token"];
        if (!string.IsNullOrWhiteSpace(token))
            await AcceptAsync(token, byQuery: true);
        await base.OnConnectedAsync();
    }

    /// <summary>The first message of the current bridge page: its token, read from the address fragment.</summary>
    public async Task Authenticate(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            Context.Abort();
            return;
        }
        await AcceptAsync(token, byQuery: false);
    }

    private async Task AcceptAsync(string token, bool byQuery)
    {
        DateTime now = _clock.GetUtcNow().UtcDateTime;
        ObsConnection? connection = await FindByTokenAsync(token, now);
        if (connection is null || (byQuery && !(connection.LegacyBridgeAddressAllowedUntil > now)))
        {
            _logger.LogWarning(
                "OBS bridge rejected: unknown, disabled or expired bridge token (old address form: {ByQuery}).",
                byQuery
            );
            Context.Abort();
            return;
        }

        await RecordAddressFormAsync(connection, byQuery, now);
        _open.Track(Context, connection.BroadcasterId, BridgeTokenSeal.Hash(token));
        await RegisterAsync(connection, now);
    }

    // The bridge token IS the tenant selector — the lookup ignores the (unset) tenant filter. Only the hash is
    // matched: the startup backfill hashed every older plain token, so the plain column can be emptied.
    private async Task<ObsConnection?> FindByTokenAsync(string token, DateTime now)
    {
        string hash = BridgeTokenSeal.Hash(token);
        return await _db
            .ObsConnections.IgnoreQueryFilters()
            .FirstOrDefaultAsync(ObsConnection.Accepting(hash, now));
    }

    // The OBS and VTS pages show a notice while a source still connects by the old address form.
    private async Task RecordAddressFormAsync(ObsConnection connection, bool byQuery, DateTime now)
    {
        DateTime? lastUsedAt = byQuery switch
        {
            true => now,
            false => null,
        };
        if (connection.LegacyBridgeAddressLastUsedAt == lastUsedAt)
            return;

        connection.LegacyBridgeAddressLastUsedAt = lastUsedAt;
        await _db.SaveChangesAsync(Context.ConnectionAborted);
    }

    // One OBS per streamer: a bridge that came in by the key of a linked channel serves the main channel.
    private async Task RegisterAsync(ObsConnection keyRow, DateTime connectedAt)
    {
        Guid mainId = await ConfigOwner.ResolveAsync(
            _db,
            keyRow.BroadcasterId,
            Context.ConnectionAborted
        );
        ObsConnection connection = keyRow;
        if (mainId != keyRow.BroadcasterId)
        {
            Context.Items[LinkedKeyItem] = true;
            connection = await FindOfChannelAsync(mainId) ?? keyRow;
        }

        ConnectionChannels[Context.ConnectionId] = mainId;
        ConnectedAt[Context.ConnectionId] = connectedAt;
        await _bridges.RegisterAsync(
            mainId,
            Context.ConnectionId,
            connectedAt,
            Context.ConnectionAborted
        );

        // Hand the bridge the channel's OBS-WebSocket password (null when passwordless) and LOCAL port so its
        // OBS leg connects to the right endpoint and Identify handshake authenticates. Without the password the
        // bridge registers here ("connected") but every command fails OBS auth ("not reachable") whenever the
        // streamer's OBS-WS has auth on (the default). Without the real port a streamer who moved OBS-WS off its
        // 4455 default is never reachable — the stored Host is meaningless here (the bridge always runs inside
        // OBS on the SAME machine, so it is always 127.0.0.1; only a non-default port can genuinely differ).
        string? obsPassword = await _connections.GetPasswordForTransportAsync(
            connection.BroadcasterId,
            Context.ConnectionAborted
        );
        await Clients.Caller.SetObsCredentials(
            obsPassword,
            connection.Port ?? ObsConnectionDefaults.Port,
            connection.EventSubscriptionsMask
        );

        _logger.LogInformation(
            "OBS bridge connected for {Channel} ({Connection}).",
            mainId,
            Context.ConnectionId
        );
    }

    // The hub has no tenant of its own, so the filters are off and both conditions are spelled out.
    private Task<ObsConnection?> FindOfChannelAsync(Guid broadcasterId) =>
        _db
            .ObsConnections.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(
                row => row.BroadcasterId == broadcasterId && row.DeletedAt == null,
                Context.ConnectionAborted
            );

    /// <summary>
    /// A main channel on a direct link already hears its OBS there, so an old bridge of a linked channel in the
    /// same OBS would tell every event twice. Without a main connection there is no second source.
    /// </summary>
    private async Task<bool> IsSecondSourceAsync(Guid mainId)
    {
        if (!Context.Items.ContainsKey(LinkedKeyItem))
            return false;
        ObsConnection? main = await FindOfChannelAsync(mainId);
        return main is not null and not { IsEnabled: true, Mode: "bridge" };
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        _open.Remove(Context.ConnectionId);
        ConnectedAt.TryRemove(Context.ConnectionId, out _);
        if (ConnectionChannels.TryRemove(Context.ConnectionId, out Guid broadcasterId))
        {
            await _bridges.UnregisterAsync(broadcasterId, Context.ConnectionId);
            _logger.LogInformation(
                "OBS bridge disconnected for {Channel} ({Connection}).",
                broadcasterId,
                Context.ConnectionId
            );
        }
        await base.OnDisconnectedAsync(exception);
    }

    /// <summary>The bridge answers one pushed command: same id, the raw outcome — OBS or VTS alike.</summary>
    public Task AckCommand(Guid commandId, bool ok, string? responseDataJson, string? error)
    {
        if (!ConnectionChannels.TryGetValue(Context.ConnectionId, out Guid broadcasterId))
            return Task.CompletedTask; // never authenticated — ignore
        _commands.Complete(broadcasterId, commandId, new(ok, responseDataJson, error));
        return Task.CompletedTask;
    }

    /// <summary>
    /// The bridge page reached OBS. The page may have joined long before OBS opened, so the dashboard hears
    /// it again now and asks OBS once more.
    /// </summary>
    public async Task ObsReady()
    {
        Guid? broadcasterId = await LeaderChannelAsync(nameof(ObsReady));
        if (broadcasterId is null)
            return;

        ObsBridgeStatusDto status = await _bridges.GetStatusAsync(
            broadcasterId.Value,
            Context.ConnectionAborted
        );
        _events.Publish(
            new ObsBridgeStateChangedEvent
            {
                BroadcasterId = broadcasterId.Value,
                OccurredAt = _clock.GetUtcNow(),
                InstanceCount = status.InstanceCount,
                HasLeader = status.HasLeader,
            }
        );
    }

    /// <summary>
    /// Every bridge forwards the OBS events it sees; only the leader's are published, so a channel with
    /// several bridges never fires one event twice.
    /// </summary>
    public async Task ForwardObsEvent(string eventType, string? eventDataJson)
    {
        Guid? broadcasterId = await LeaderChannelAsync(eventType);
        if (broadcasterId is null || await IsSecondSourceAsync(broadcasterId.Value))
            return;

        _events.Publish(
            new ObsEventReceivedEvent
            {
                BroadcasterId = broadcasterId.Value,
                OccurredAt = _clock.GetUtcNow(),
                ObsEventType = eventType,
                DataJson = eventDataJson ?? "{}",
            }
        );
    }

    /// <summary>
    /// Only the leader's VTS events are published (one relay carries both — vtube-studio.md D1), and only
    /// what the channel chose: a link switched off or an unchecked kind fires nothing, as on a direct link.
    /// </summary>
    public async Task ForwardVtsEvent(string eventType, string? payloadJson)
    {
        Guid? broadcasterId = await LeaderChannelAsync(eventType);
        if (broadcasterId is null || !await ChoseVtsEventAsync(broadcasterId.Value, eventType))
            return;

        _events.Publish(
            new Domain.Vts.Events.VtsEventReceived
            {
                BroadcasterId = broadcasterId.Value,
                OccurredAt = _clock.GetUtcNow(),
                EventType = eventType,
                PayloadJson = payloadJson ?? "{}",
            }
        );
    }

    private async Task<bool> ChoseVtsEventAsync(Guid broadcasterId, string eventType)
    {
        // The hub has no tenant of its own, so the filters are off and both conditions are spelled out.
        VtsConnection? config = await _db
            .VtsConnections.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(
                c => c.BroadcasterId == broadcasterId && c.DeletedAt == null,
                Context.ConnectionAborted
            );
        return config is { IsEnabled: true, Mode: "bridge" }
            && DirectVtsTransport.MaskedEvents(config.EventSubscriptionsMask).Contains(eventType);
    }

    /// <summary>The caller's channel when it is authenticated, the event is named and the caller leads; else null.</summary>
    private async Task<Guid?> LeaderChannelAsync(string eventType)
    {
        if (!ConnectionChannels.TryGetValue(Context.ConnectionId, out Guid broadcasterId))
            return null;
        if (string.IsNullOrWhiteSpace(eventType))
            return null;

        string? leader = await _bridges.GetLeaderAsync(broadcasterId, Context.ConnectionAborted);
        return leader == Context.ConnectionId ? broadcasterId : null;
    }
}
