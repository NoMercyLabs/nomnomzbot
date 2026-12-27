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

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Vts.Dtos;
using NomNomzBot.Application.Vts.Services;
using NomNomzBot.Domain.Vts.Entities;
using NomNomzBot.Infrastructure.Obs.Transport;
using NomNomzBot.Infrastructure.Platform.Deployment;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Vts.Transport;

namespace NomNomzBot.Infrastructure.Vts;

/// <summary>
/// VTS connection configuration over the P.19 row (vtube-studio.md §3). The plugin token — granted
/// once by the streamer approving the in-VTS popup — is sealed through the token vault (provider
/// <c>vts</c>, field <c>plugin_token</c>) and can only be OPENED by the transport; no API path ever
/// returns it. Upserts never touch the token (the authorize flow owns it); storing a new token flips
/// <c>Status</c> to <c>authorized</c>.
/// </summary>
public class VtsConnectionService : IVtsConnectionService
{
    private const string SecretProvider = "vts";
    private const string SecretField = "plugin_token";

    private readonly IApplicationDbContext _db;
    private readonly ITokenProtector _tokenProtector;
    private readonly TimeProvider _clock;
    private readonly DeploymentContext _deployment;
    private readonly DirectVtsTransport? _transport;
    private readonly IVtsTransport? _link;

    public VtsConnectionService(
        IApplicationDbContext db,
        ITokenProtector tokenProtector,
        TimeProvider clock,
        DeploymentContext deployment,
        DirectVtsTransport? transport = null,
        IVtsTransport? link = null
    )
    {
        _db = db;
        _tokenProtector = tokenProtector;
        _clock = clock;
        _deployment = deployment;
        _transport = transport;
        _link = link;
    }

    public async Task<Result<VtsConnectionDto>> GetAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        VtsConnection? connection = await FindAsync(broadcasterId, ct);
        return Result.Success(ToDto(connection ?? new VtsConnection()));
    }

    public async Task<Result<VtsConnectionDto>> UpsertAsync(
        Guid broadcasterId,
        UpsertVtsConnectionRequest request,
        CancellationToken ct = default
    )
    {
        string endpoint = string.IsNullOrWhiteSpace(request.Endpoint) switch
        {
            true => VtsConnectionDefaults.Endpoint,
            false => request.Endpoint.Trim(),
        };
        if (
            request is { Mode: "direct", IsEnabled: true }
            && await DirectLinkAddress.IsRefusedAsync(_deployment, endpoint, ct)
        )
            return Result.Failure<VtsConnectionDto>(
                DirectLinkAddress.Reason("VTube Studio"),
                DirectLinkAddress.VtsRefusedCode
            );

        VtsConnection? connection = await FindAsync(broadcasterId, ct);
        if (connection is null)
        {
            connection = new() { BroadcasterId = broadcasterId };
            _db.VtsConnections.Add(connection);
        }

        bool wasLive = connection.Status == VtsLinkStatus.Connected;
        bool linkChanged =
            connection.Mode != request.Mode
            || connection.Endpoint != endpoint
            || (request.EventSubscriptionsMask ?? connection.EventSubscriptionsMask)
                != connection.EventSubscriptionsMask;

        connection.Mode = request.Mode;
        connection.Endpoint = endpoint;
        connection.IsEnabled = request.IsEnabled;
        // This save fits, so an old refusal is over: back to what the stored approval says.
        if (connection.Status == DirectLinkAddress.RefusedStatus)
            connection.Status = connection.PluginTokenCipher switch
            {
                null => VtsConnectionDefaults.Status,
                _ => "authorized",
            };
        if (request.EventSubscriptionsMask is { } mask)
            connection.EventSubscriptionsMask = mask;

        await _db.SaveChangesAsync(ct);
        if (!connection.IsEnabled || linkChanged)
            await CloseSessionAsync(broadcasterId, ct);
        // A live link takes the new settings at once, so its events do not stop until the next command.
        if (connection.IsEnabled && linkChanged && wasLive && _link is not null)
            await _link.RequestAsync(broadcasterId, "APIStateRequest", null, ct);
        return Result.Success(ToDto(connection));
    }

    public async Task<Result> DisconnectAsync(Guid broadcasterId, CancellationToken ct = default)
    {
        VtsConnection? connection = await FindAsync(broadcasterId, ct);
        if (connection is not null)
        {
            connection.IsEnabled = false;
            connection.PluginTokenCipher = null;
            connection.Status = VtsConnectionDefaults.Status;
            BridgeTokenSeal.Clear(connection);
            await _db.SaveChangesAsync(ct);
        }

        await CloseSessionAsync(broadcasterId, ct);
        return Result.Success();
    }

    private Task CloseSessionAsync(Guid broadcasterId, CancellationToken ct) =>
        _transport?.CloseAsync(broadcasterId, ct) ?? Task.CompletedTask;

    public async Task<Result<VtsConnectionDto>> RotateBridgeTokenAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        VtsConnection? connection = await FindAsync(broadcasterId, ct);
        if (connection is null)
            return Errors.NotFound<VtsConnectionDto>("VTS connection", broadcasterId.ToString());

        BridgeTokenSeal.Issue(connection, _clock.GetUtcNow().UtcDateTime);
        await _db.SaveChangesAsync(ct);
        return Result.Success(ToDto(connection));
    }

    public async Task<string?> GetPluginTokenForTransportAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        VtsConnection? connection = await FindAsync(broadcasterId, ct);
        if (connection?.PluginTokenCipher is null)
            return null;
        return await _tokenProtector.TryUnprotectAsync(
            connection.PluginTokenCipher,
            Context(broadcasterId),
            ct
        );
    }

    public async Task<Result> StorePluginTokenAsync(
        Guid broadcasterId,
        string pluginToken,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(pluginToken))
            return Errors.ValidationFailed("An empty plugin token cannot be stored.");

        VtsConnection? connection = await FindAsync(broadcasterId, ct);
        if (connection is null)
        {
            connection = new() { BroadcasterId = broadcasterId };
            _db.VtsConnections.Add(connection);
        }

        connection.PluginTokenCipher = await _tokenProtector.ProtectAsync(
            pluginToken,
            Context(broadcasterId),
            ct
        );
        connection.Status = "authorized";
        await _db.SaveChangesAsync(ct);
        return Result.Success();
    }

    private async Task<VtsConnection?> FindAsync(Guid broadcasterId, CancellationToken ct) =>
        await _db.VtsConnections.FirstOrDefaultAsync(c => c.BroadcasterId == broadcasterId, ct);

    private static TokenProtectionContext Context(Guid broadcasterId) =>
        new(broadcasterId.ToString(), SecretProvider, SecretField);

    private static VtsConnectionDto ToDto(VtsConnection c) =>
        new(
            c.Mode,
            c.Endpoint,
            HasPluginToken: c.PluginTokenCipher is not null,
            HasBridgeToken: c.BridgeTokenHash is not null,
            c.EventSubscriptionsMask,
            c.IsEnabled,
            c.Status,
            c.LastConnectedAt,
            [
                .. DirectVtsTransport.EventBits.Select(
                    (name, index) =>
                        new EventKindDto(
                            name,
                            1 << index,
                            (VtsConnectionDefaults.EventSubscriptionsMask & (1 << index)) != 0
                        )
                ),
            ]
        );
}
