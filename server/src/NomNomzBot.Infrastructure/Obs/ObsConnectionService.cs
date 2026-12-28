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
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Domain.Obs.Entities;
using NomNomzBot.Infrastructure.Obs.Transport;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Platform.Deployment;
using NomNomzBot.Infrastructure.Platform.Security;

namespace NomNomzBot.Infrastructure.Obs;

/// <summary>
/// OBS connection configuration over the P.14 row (obs-control.md §3). The OBS-WS password is sealed
/// through the token vault (per-subject DEK, AAD-bound to <c>obs/password</c> — obs-control.md §1
/// names the AEAD custody; as built it rides <see cref="ITokenProtector"/>, the platform's
/// secret-custody facade over that cipher) and can only be OPENED by the direct transport — no API
/// path ever returns it. The bridge token is minted lazily on first setup ask; a rotate keeps the old
/// one working for <see cref="BridgeTokenSeal.RotationGrace"/>.
/// </summary>
public class ObsConnectionService : IObsConnectionService
{
    private const string SecretProvider = "obs";
    private const string SecretField = "password";
    private const string MaskedToken = "********";

    private readonly IApplicationDbContext _db;
    private readonly ITokenProtector _tokenProtector;
    private readonly TimeProvider _clock;
    private readonly DeploymentContext _deployment;
    private readonly DirectObsTransport? _transport;

    public ObsConnectionService(
        IApplicationDbContext db,
        ITokenProtector tokenProtector,
        TimeProvider clock,
        DeploymentContext deployment,
        DirectObsTransport? transport = null
    )
    {
        _db = db;
        _tokenProtector = tokenProtector;
        _clock = clock;
        _deployment = deployment;
        _transport = transport;
    }

    public async Task<Result<ObsConnectionDto>> GetAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        ObsConnection? connection = await FindAsync(broadcasterId, ct);
        return Result.Success(ToDto(connection ?? new ObsConnection()));
    }

    public async Task<Result<ObsConnectionDto>> UpsertAsync(
        Guid broadcasterId,
        UpsertObsConnectionRequest request,
        CancellationToken ct = default
    )
    {
        string host = string.IsNullOrWhiteSpace(request.Host) switch
        {
            true => ObsConnectionDefaults.Host,
            false => request.Host.Trim(),
        };
        string endpoint = DirectObsTransport.Endpoint(host, request.Port);
        if (
            request is { Mode: "direct", IsEnabled: true }
            && await DirectLinkAddress.IsRefusedAsync(_deployment, endpoint, ct)
        )
            return Result.Failure<ObsConnectionDto>(
                DirectLinkAddress.Reason("OBS"),
                DirectLinkAddress.ObsRefusedCode
            );

        ObsConnection? connection = await FindAsync(broadcasterId, ct);
        if (connection is null)
        {
            connection = new() { BroadcasterId = broadcasterId };
            _db.ObsConnections.Add(connection);
        }

        int port = request.Port ?? ObsConnectionDefaults.Port;
        // A live session was opened with the old values, so a change of any of them ends it.
        bool linkChanged =
            request.Password is not null
            || connection.Mode != request.Mode
            || connection.Host != host
            || connection.Port != port
            || (
                request.EventSubscriptionsMask is { } wanted
                && wanted != connection.EventSubscriptionsMask
            );

        connection.Mode = request.Mode;
        connection.Host = host;
        connection.Port = port;
        connection.IsEnabled = request.IsEnabled;
        // The error belongs to the old values, or to a refusal this save has passed.
        if (linkChanged || DirectLinkAddress.IsReason(connection.LastError))
            connection.LastError = null;
        if (request.EventSubscriptionsMask is { } mask)
            connection.EventSubscriptionsMask = mask;

        // Write-only password semantics: null keeps the stored secret, "" clears it, anything else re-seals.
        if (request.Password is not null)
        {
            connection.PasswordCipher = (request.Password.Length == 0) switch
            {
                true => null,
                false => await _tokenProtector.ProtectAsync(
                    request.Password,
                    Context(broadcasterId),
                    ct
                ),
            };
        }

        await _db.SaveChangesAsync(ct);
        if (!connection.IsEnabled || linkChanged)
            await CloseSessionAsync(broadcasterId, ct);
        return Result.Success(ToDto(connection));
    }

    public async Task<Result> DisconnectAsync(Guid broadcasterId, CancellationToken ct = default)
    {
        ObsConnection? connection = await FindAsync(broadcasterId, ct);
        if (connection is not null)
        {
            connection.IsEnabled = false;
            connection.PasswordCipher = null;
            EndBridgeKey(connection);
        }
        foreach (ObsConnection linked in await LinkedRowsWithKeyAsync(broadcasterId, ct))
            EndBridgeKey(linked);
        await _db.SaveChangesAsync(ct);

        await CloseSessionAsync(broadcasterId, ct);
        return Result.Success();
    }

    private static void EndBridgeKey(ObsConnection connection)
    {
        BridgeTokenSeal.Clear(connection);
        connection.LegacyBridgeAddressAllowedUntil = null;
        connection.LegacyBridgeAddressLastUsedAt = null;
    }

    // A key of a linked channel opens the OBS of the main channel, so it ends together with the main key.
    // For a linked channel itself this is always empty: it never ends a key of the main channel.
    private async Task<List<ObsConnection>> LinkedRowsWithKeyAsync(
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        List<Guid> channels = await ConfigOwner.ChannelsRunningAsync(_db, broadcasterId, ct);
        channels.Remove(broadcasterId);
        if (channels.Count == 0)
            return [];

        return await _db
            .ObsConnections.IgnoreQueryFilters()
            .Where(row =>
                channels.Contains(row.BroadcasterId)
                && row.DeletedAt == null
                && row.BridgeTokenHash != null
            )
            .ToListAsync(ct);
    }

    private Task CloseSessionAsync(Guid broadcasterId, CancellationToken ct) =>
        _transport?.CloseAsync(broadcasterId, ct) ?? Task.CompletedTask;

    public async Task<Result<ObsBridgeSetupDto>> RotateBridgeTokenAsync(
        Guid broadcasterId,
        string backendUrl,
        CancellationToken ct = default
    )
    {
        ObsConnection? connection = await FindAsync(broadcasterId, ct);
        if (connection is null)
            return Errors.NotFound<ObsBridgeSetupDto>("OBS connection", broadcasterId.ToString());

        DateTime now = _clock.GetUtcNow().UtcDateTime;
        string token = BridgeTokenSeal.Issue(connection, now);
        connection.LegacyBridgeAddressLastUsedAt = null;
        // The new key of a linked channel is shown to nobody: only the old one matters, for its grace.
        foreach (ObsConnection linked in await LinkedRowsWithKeyAsync(broadcasterId, ct))
            BridgeTokenSeal.Issue(linked, now);
        await _db.SaveChangesAsync(ct);
        return Result.Success(RevealedSetup(backendUrl, token));
    }

    public async Task<Result<ObsBridgeSetupDto>> GetBridgeSetupAsync(
        Guid broadcasterId,
        string backendUrl,
        CancellationToken ct = default
    )
    {
        ObsConnection? connection = await FindAsync(broadcasterId, ct);
        if (connection is null)
        {
            connection = new() { BroadcasterId = broadcasterId, Mode = "bridge" };
            _db.ObsConnections.Add(connection);
        }
        if (connection.BridgeTokenHash is not null)
            return Result.Success(MaskedSetup(backendUrl));

        string token = BridgeTokenSeal.Issue(connection, _clock.GetUtcNow().UtcDateTime);
        await _db.SaveChangesAsync(ct);
        return Result.Success(RevealedSetup(backendUrl, token));
    }

    public async Task<string?> GetPasswordForTransportAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        ObsConnection? connection = await FindAsync(broadcasterId, ct);
        if (connection?.PasswordCipher is null)
            return null;
        return await _tokenProtector.TryUnprotectAsync(
            connection.PasswordCipher,
            Context(broadcasterId),
            ct
        );
    }

    private async Task<ObsConnection?> FindAsync(Guid broadcasterId, CancellationToken ct) =>
        await _db.ObsConnections.FirstOrDefaultAsync(c => c.BroadcasterId == broadcasterId, ct);

    private static TokenProtectionContext Context(Guid broadcasterId) =>
        new(broadcasterId.ToString(), SecretProvider, SecretField);

    // The token rides the fragment, which the browser never sends to a server, so no access log holds it.
    private static string BridgeAddress(string backendUrl, string token) =>
        $"{backendUrl.TrimEnd('/')}/obs-bridge#token={token}";

    private static ObsBridgeSetupDto RevealedSetup(string backendUrl, string token) =>
        new(BridgeAddress(backendUrl, token), IsRevealed: true);

    private static ObsBridgeSetupDto MaskedSetup(string backendUrl) =>
        new(BridgeAddress(backendUrl, MaskedToken), IsRevealed: false);

    private static ObsConnectionDto ToDto(ObsConnection c) =>
        new(
            c.Mode,
            c.Host,
            c.Port,
            HasPassword: c.PasswordCipher is not null,
            HasBridgeToken: c.BridgeTokenHash is not null,
            c.EventSubscriptionsMask,
            c.IsEnabled,
            c.LastConnectedAt,
            c.LastError,
            [
                .. ObsEventKinds.All.Select(k => new EventKindDto(
                    k.Name,
                    k.Bit,
                    (ObsConnectionDefaults.EventSubscriptionsMask & k.Bit) != 0
                )),
            ],
            LegacyBridgeAddressInUse: c.LegacyBridgeAddressLastUsedAt is not null,
            c.LegacyBridgeAddressAllowedUntil
        );
}
