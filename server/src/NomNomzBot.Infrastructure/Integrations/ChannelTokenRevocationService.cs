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
using NomNomzBot.Application.Contracts.Discord;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Integrations.Dtos;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Domain.Automation.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Entities;

namespace NomNomzBot.Infrastructure.Integrations;

/// <summary>
/// The channel kill switch. Discord servers go through the Discord disconnect (it revokes at Discord and in the
/// vault); every other live vault connection is revoked at its provider and then locally. The legacy copies of
/// the tokens in the Services table are cleared and the automation API tokens are revoked last. A provider that refuses is reported, never a blocker.
/// </summary>
public sealed class ChannelTokenRevocationService : IChannelTokenRevocationService
{
    private const string Reason = "channel_kill_switch";

    private readonly IApplicationDbContext _db;
    private readonly IIntegrationTokenVault _vault;
    private readonly IProviderTokenRevocationService _providerRevocation;
    private readonly IDiscordGuildService _discord;

    public ChannelTokenRevocationService(
        IApplicationDbContext db,
        IIntegrationTokenVault vault,
        IProviderTokenRevocationService providerRevocation,
        IDiscordGuildService discord
    )
    {
        _db = db;
        _vault = vault;
        _providerRevocation = providerRevocation;
        _discord = discord;
    }

    public async Task<Result<ChannelTokenRevocationDto>> RevokeAllAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        List<Guid> guildLinkIds = await _db
            .DiscordGuildConnections.Where(link => link.BroadcasterId == broadcasterId)
            .Select(link => link.Id)
            .ToListAsync(cancellationToken);
        foreach (Guid guildLinkId in guildLinkIds)
        {
            Result left = await _discord.DisconnectAsync(
                broadcasterId,
                guildLinkId,
                cancellationToken
            );
            if (left.IsFailure)
                return left.WithValue<ChannelTokenRevocationDto>(null!);
        }

        Result<IReadOnlyList<IntegrationConnectionDto>> listed = await _vault.ListConnectionsAsync(
            broadcasterId,
            cancellationToken
        );
        if (listed.IsFailure)
            return listed.WithValue<ChannelTokenRevocationDto>(null!);

        List<string> providerFailures = [];
        int revoked = guildLinkIds.Count;
        foreach (
            IntegrationConnectionDto connection in listed.Value.Where(c =>
                c.Status != AuthEnums.IntegrationStatus.Revoked
            )
        )
        {
            Result remote = await _providerRevocation.RevokeAtProviderAsync(
                broadcasterId,
                connection.Id,
                connection.Provider,
                cancellationToken
            );
            if (remote.IsFailure)
                providerFailures.Add(connection.Provider);

            Result local = await _vault.RevokeConnectionAsync(
                connection.Id,
                Reason,
                cancellationToken
            );
            if (local.IsFailure)
                return local.WithValue<ChannelTokenRevocationDto>(null!);
            revoked++;
        }

        await ClearLegacyServiceTokensAsync(broadcasterId, cancellationToken);
        await RevokeAutomationApiTokensAsync(broadcasterId, cancellationToken);
        return Result.Success(new ChannelTokenRevocationDto(revoked, providerFailures));
    }

    private async Task RevokeAutomationApiTokensAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        List<AutomationApiToken> apiTokens = await _db
            .AutomationApiTokens.IgnoreQueryFilters()
            .Where(token =>
                token.BroadcasterId == broadcasterId
                && token.RevokedAt == null
                && token.DeletedAt == null
            )
            .ToListAsync(cancellationToken);
        DateTime revokedAt = DateTime.UtcNow;
        foreach (AutomationApiToken apiToken in apiTokens)
            apiToken.RevokedAt = revokedAt;

        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task ClearLegacyServiceTokensAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        List<Service> services = await _db
            .Services.Where(s => s.BroadcasterId == broadcasterId)
            .ToListAsync(cancellationToken);
        foreach (Service service in services)
        {
            service.AccessToken = null;
            service.RefreshToken = null;
            service.TokenExpiry = null;
            service.Enabled = false;
        }

        await _db.SaveChangesAsync(cancellationToken);
    }
}
