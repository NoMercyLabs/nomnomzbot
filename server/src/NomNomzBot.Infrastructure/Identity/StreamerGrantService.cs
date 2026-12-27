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
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Infrastructure.Identity.Login;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// <see cref="IStreamerGrantService"/> over the token vault. A person's own grant is a connection without a
/// channel. The channels are other tenants than the one of the request, so the reads look past the filters.
/// </summary>
public sealed class StreamerGrantService(
    IApplicationDbContext db,
    IIntegrationTokenVault vault,
    IOAuthProviderRegistry providers
) : IStreamerGrantService
{
    public async Task<Result> KeepAsync(
        Guid userId,
        ExternalIdentityProof proof,
        CancellationToken cancellationToken = default
    )
    {
        if (proof.Grant is not { } grant)
            return Result.Success();

        Result<OAuthProviderDescriptor> descriptor = providers.Resolve(proof.Provider, Guid.Empty);
        if (descriptor.IsFailure)
            return descriptor;

        return await StoreAsync(
            new(
                BroadcasterId: null,
                proof.Provider,
                proof.ProviderUserId,
                proof.Username,
                grant.Scopes,
                grant.ClientId,
                descriptor.Value.IsByok,
                ConnectedByUserId: userId,
                SettingsJson: null
            ),
            grant.Tokens,
            cancellationToken
        );
    }

    public async Task<Result<Guid>> FindConnectionAsync(
        Guid userId,
        string provider,
        string accountId,
        CancellationToken cancellationToken = default
    )
    {
        if (StreamerScopes.For(providers, provider).Count == 0)
            return Result.Failure<Guid>(
                "The bot cannot make a channel on this platform.",
                "CAPABILITY_UNSUPPORTED"
            );

        IntegrationConnection? personal = await PersonalGrantAsync(
            provider,
            accountId,
            cancellationToken
        );
        if (personal is not null)
            return Result.Success(personal.Id);

        List<IntegrationConnection> held = await ChannelConnectionsAsync(
            userId,
            provider,
            cancellationToken
        );
        IntegrationConnection? sameAccount = held.FirstOrDefault(connection =>
            connection.ProviderAccountId == accountId
        );
        return sameAccount switch
        {
            null => Errors.StreamerPermissionsNeeded<Guid>(),
            _ => Result.Success(sameAccount.Id),
        };
    }

    public async Task<Result> HandOverAsync(
        Guid channelId,
        string provider,
        string accountId,
        CancellationToken cancellationToken = default
    )
    {
        IntegrationConnection? personal = await PersonalGrantAsync(
            provider,
            accountId,
            cancellationToken
        );
        if (personal is null)
            return Result.Success();

        Guid ownerUserId = await db
            .Channels.IgnoreQueryFilters()
            .Where(channel => channel.Id == channelId)
            .Select(channel => channel.OwnerUserId)
            .FirstAsync(cancellationToken);
        List<IntegrationConnection> connections = await ChannelConnectionsAsync(
            ownerUserId,
            provider,
            cancellationToken
        );
        // The same account on a second channel would make the bot read and answer that chat twice.
        IntegrationConnection? held =
            connections.FirstOrDefault(connection => connection.ProviderAccountId == accountId)
            ?? connections.FirstOrDefault(connection => connection.BroadcasterId == channelId);

        if (held is null || !MustStay(held, personal))
        {
            Result moved = await MoveAsync(personal, held, channelId, cancellationToken);
            if (moved.IsFailure)
                return moved;
        }

        return await vault.RevokeConnectionAsync(
            personal.Id,
            "The channel uses this sign-in now.",
            cancellationToken
        );
    }

    /// <summary>True when the personal grant would take something away from the connection a channel uses.</summary>
    private static bool MustStay(IntegrationConnection held, IntegrationConnection personal)
    {
        bool isOtherAccount =
            held.ProviderAccountId is not null
            && held.ProviderAccountId != personal.ProviderAccountId;
        // A channel with its own app refreshes with that app, which refuses a token of another one.
        bool isOtherApp = held.ClientId is not null && held.ClientId != personal.ClientId;
        return isOtherAccount || isOtherApp || held.Scopes.Except(personal.Scopes).Any();
    }

    private async Task<Result> MoveAsync(
        IntegrationConnection personal,
        IntegrationConnection? held,
        Guid channelId,
        CancellationToken cancellationToken
    )
    {
        Result<DecryptedTokenDto> access = await vault.GetAccessTokenAsync(
            personal.Id,
            cancellationToken
        );
        if (access.IsFailure)
            return access;
        Result<DecryptedTokenDto> refresh = await vault.GetRefreshTokenAsync(
            personal.Id,
            cancellationToken
        );

        return await StoreAsync(
            new(
                held?.BroadcasterId ?? channelId,
                personal.Provider,
                personal.ProviderAccountId,
                personal.ProviderAccountName,
                personal.Scopes,
                personal.ClientId,
                personal.IsByok,
                personal.ConnectedByUserId,
                held?.Settings
            ),
            new(
                access.Value.Value,
                refresh.IsSuccess ? refresh.Value.Value : null,
                AppToken: null,
                access.Value.ExpiresAt
            ),
            cancellationToken
        );
    }

    private async Task<Result> StoreAsync(
        UpsertConnectionDto connection,
        StoreTokensDto tokens,
        CancellationToken cancellationToken
    )
    {
        Result<IntegrationConnectionDto> stored = await vault.UpsertConnectionAsync(
            connection,
            cancellationToken
        );
        if (stored.IsFailure)
            return stored;

        return await vault.StoreTokensAsync(
            stored.Value.Id,
            tokens,
            connection.Scopes,
            cancellationToken
        );
    }

    private Task<IntegrationConnection?> PersonalGrantAsync(
        string provider,
        string accountId,
        CancellationToken cancellationToken
    ) =>
        db
            .IntegrationConnections.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                connection =>
                    connection.BroadcasterId == null
                    && connection.Provider == provider
                    && connection.ProviderAccountId == accountId
                    && connection.Status == AuthEnums.IntegrationStatus.Connected
                    && connection.DeletedAt == null,
                cancellationToken
            );

    private Task<List<IntegrationConnection>> ChannelConnectionsAsync(
        Guid ownerUserId,
        string provider,
        CancellationToken cancellationToken
    ) =>
        db
            .IntegrationConnections.IgnoreQueryFilters()
            .Where(connection =>
                connection.Provider == provider
                && connection.Status != AuthEnums.IntegrationStatus.Revoked
                && connection.DeletedAt == null
                && db.Channels.IgnoreQueryFilters()
                    .Any(channel =>
                        channel.Id == connection.BroadcasterId
                        && channel.OwnerUserId == ownerUserId
                        && channel.DeletedAt == null
                    )
            )
            .OrderByDescending(connection => connection.ConnectedAt)
            .ToListAsync(cancellationToken);
}
