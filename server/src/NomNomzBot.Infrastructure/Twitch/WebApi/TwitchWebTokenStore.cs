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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch.WebApi;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Twitch.WebApi;

/// <inheritdoc />
public sealed class TwitchWebTokenStore(IApplicationDbContext db, IIntegrationTokenVault vault)
    : ITwitchWebTokenStore
{
    private const string NotSaved = "No Twitch web session token is saved for this channel.";

    public async Task<bool> HasTokenAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    ) => await ConnectionIdAsync(broadcasterId, cancellationToken) is not null;

    public async Task<Result> SaveAsync(
        Guid broadcasterId,
        Guid ownerUserId,
        string token,
        CancellationToken cancellationToken = default
    )
    {
        Result<IntegrationConnectionDto> connection = await vault.UpsertConnectionAsync(
            new UpsertConnectionDto(
                broadcasterId,
                AuthEnums.IntegrationProvider.TwitchWeb,
                ProviderAccountId: null,
                ProviderAccountName: null,
                Scopes: [],
                ClientId: null,
                IsByok: false,
                ConnectedByUserId: ownerUserId,
                SettingsJson: null
            ),
            cancellationToken
        );
        if (connection.IsFailure)
            return connection;

        return await vault.StoreTokensAsync(
            connection.Value.Id,
            new StoreTokensDto(token, RefreshToken: null, AppToken: null, AccessExpiresAt: null),
            cancellationToken: cancellationToken
        );
    }

    public async Task<Result> RemoveAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        Guid? connectionId = await ConnectionIdAsync(broadcasterId, cancellationToken);
        if (connectionId is not { } id)
            return Result.Success();

        return await vault.RevokeConnectionAsync(id, "Removed by the owner.", cancellationToken);
    }

    public async Task<Result<string>> ReadAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        Guid? connectionId = await ConnectionIdAsync(broadcasterId, cancellationToken);
        if (connectionId is not { } id)
            return Result.Failure<string>(NotSaved, "NOT_FOUND");

        Result<DecryptedTokenDto> token = await vault.GetAccessTokenAsync(id, cancellationToken);
        if (token.IsFailure)
            return Result.Failure<string>(NotSaved, token.ErrorCode);

        return Result.Success(token.Value.Value);
    }

    private Task<Guid?> ConnectionIdAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken
    ) =>
        db
            .IntegrationConnections.IgnoreQueryFilters()
            .Where(connection =>
                connection.BroadcasterId == broadcasterId
                && connection.Provider == AuthEnums.IntegrationProvider.TwitchWeb
                && connection.Status != AuthEnums.IntegrationStatus.Revoked
                && connection.DeletedAt == null
            )
            .Select(connection => (Guid?)connection.Id)
            .FirstOrDefaultAsync(cancellationToken);
}
