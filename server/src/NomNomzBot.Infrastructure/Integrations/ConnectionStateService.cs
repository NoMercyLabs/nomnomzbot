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
using NomNomzBot.Application.Integrations.Dtos;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;

namespace NomNomzBot.Infrastructure.Integrations;

/// <summary>
/// Reads the state of a sign-in from the vault connection the bot really uses. Discord is the exception: it is
/// connected per server, so its server link decides.
/// </summary>
public sealed class ConnectionStateService(
    IApplicationDbContext db,
    IOAuthProviderRegistry registry
) : IConnectionStateService
{
    public async Task<IReadOnlyDictionary<string, ConnectionStateDto>> GetStatesAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        List<IntegrationConnection> connections = await db
            .IntegrationConnections.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(connection =>
                connection.BroadcasterId == broadcasterId && connection.DeletedAt == null
            )
            .ToListAsync(cancellationToken);
        bool hasKickLogin = await HasKickLoginAsync(broadcasterId, cancellationToken);

        // Twitch signs in with a device code, so it is no part of the redirect registry.
        List<string> providers = [AuthEnums.IntegrationProvider.Twitch, .. registry.KnownProviders];
        Dictionary<string, ConnectionStateDto> states = providers.ToDictionary(
            provider => provider,
            provider =>
                FromVault(
                    provider,
                    connections.FirstOrDefault(connection => connection.Provider == provider),
                    hasKickLogin
                )
        );
        states[AuthEnums.IntegrationProvider.Discord] = await ReadDiscordAsync(
            broadcasterId,
            cancellationToken
        );
        return states;
    }

    private static ConnectionStateDto FromVault(
        string provider,
        IntegrationConnection? connection,
        bool hasKickLogin
    )
    {
        bool connected = connection?.Status == AuthEnums.IntegrationStatus.Connected;
        return new(
            provider,
            Connected: connected,
            NeedsReauth: connection is not null && NeedsNewSignIn(connection.Status),
            DecryptFailed: connection?.Status == AuthEnums.IntegrationStatus.DecryptFailed,
            LoginOnly: !connected && provider == AuthEnums.IntegrationProvider.Kick && hasKickLogin,
            AccountName: connection?.ProviderAccountName,
            Scopes: connection?.Scopes ?? [],
            ConnectionId: connection?.Id
        );
    }

    private static bool NeedsNewSignIn(string status) =>
        status == AuthEnums.IntegrationStatus.Expired
        || AuthEnums.IntegrationStatus.RequiresReconnect(status);

    // Signing in to the dashboard with Kick gives the bot none of the rights it needs on the channel.
    private async Task<bool> HasKickLoginAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        Guid? ownerUserId = await db
            .Channels.Where(channel => channel.Id == broadcasterId)
            .Select(channel => (Guid?)channel.OwnerUserId)
            .FirstOrDefaultAsync(cancellationToken);

        return ownerUserId is not null
            && await db.UserIdentities.AnyAsync(
                identity =>
                    identity.UserId == ownerUserId.Value
                    && identity.Provider == AuthEnums.Platform.Kick,
                cancellationToken
            );
    }

    private async Task<ConnectionStateDto> ReadDiscordAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        var server = await db
            .DiscordGuildConnections.Where(link => link.BroadcasterId == broadcasterId)
            .OrderByDescending(link => link.CreatedAt)
            .Select(link => new { link.GuildName })
            .FirstOrDefaultAsync(cancellationToken);

        return new(
            AuthEnums.IntegrationProvider.Discord,
            Connected: server is not null,
            NeedsReauth: false,
            DecryptFailed: false,
            LoginOnly: false,
            AccountName: server?.GuildName,
            Scopes: [],
            ConnectionId: null
        );
    }
}
