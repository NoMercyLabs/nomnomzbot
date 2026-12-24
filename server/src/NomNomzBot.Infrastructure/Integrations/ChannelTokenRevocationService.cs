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
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Discord;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Integrations.Dtos;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Domain.Automation.Entities;
using NomNomzBot.Domain.Discord.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Infrastructure.Integrations.ChannelAccess;

namespace NomNomzBot.Infrastructure.Integrations;

/// <summary>
/// The channel kill switch: ends every link and key of one channel, each through the service that owns it.
/// A part that fails is named in the result and never stops the others.
/// </summary>
public sealed class ChannelTokenRevocationService(
    IApplicationDbContext db,
    IIntegrationTokenVault vault,
    IProviderTokenRevocationService providerRevocation,
    IDiscordGuildService discord,
    IAuthService auth,
    IEnumerable<IChannelAccessPart> parts,
    TimeProvider clock,
    ILogger<ChannelTokenRevocationService> logger
) : IChannelTokenRevocationService
{
    private const string Reason = "channel_kill_switch";

    public async Task<Result<ChannelTokenRevocationDto>> RevokeAllAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Once started it finishes: a closed browser tab must not leave half of the links on.
        CancellationToken untilDone = CancellationToken.None;
        ChannelAccessEnding ending = new(db, logger);

        foreach (IChannelAccessPart part in parts)
            await part.EndAsync(broadcasterId, ending, untilDone);

        HashSet<string> endedGuilds = await EndStoredConnectionsAsync(
            broadcasterId,
            ending,
            untilDone
        );
        await EndDiscordServersAsync(broadcasterId, endedGuilds, ending, untilDone);
        await ending.EndAsync(
            ChannelAccessParts.OwnBot,
            () => auth.DisconnectChannelBotAsync(broadcasterId, untilDone)
        );
        await ending.EndAsync(
            ChannelAccessParts.StoredServiceDetails,
            () => ClearLegacyServiceTokensAsync(broadcasterId, untilDone)
        );
        await ending.EndAsync(
            ChannelAccessParts.ApiKeys,
            () => RevokeAutomationApiTokensAsync(broadcasterId, untilDone)
        );
        return Result.Success(ending.ToDto());
    }

    /// <summary>Tells each service first, while the token can still be read, then ends the connection here.</summary>
    /// <returns>The Discord servers whose connection ended, so their link is not counted twice.</returns>
    private async Task<HashSet<string>> EndStoredConnectionsAsync(
        Guid broadcasterId,
        ChannelAccessEnding ending,
        CancellationToken ct
    )
    {
        List<IntegrationConnectionDto> live = [];
        await ending.EndAsync(
            ChannelAccessParts.StoredConnections,
            async () =>
            {
                Result<IReadOnlyList<IntegrationConnectionDto>> listed =
                    await vault.ListConnectionsAsync(broadcasterId, ct);
                if (listed.IsSuccess)
                    live.AddRange(
                        listed.Value.Where(connection =>
                            connection.Status != AuthEnums.IntegrationStatus.Revoked
                        )
                    );
                return listed;
            }
        );

        HashSet<string> endedGuilds = [];
        foreach (IntegrationConnectionDto connection in live)
        {
            bool told = await TellServiceAsync(broadcasterId, connection, ct);
            bool ended = await ending.EndAsync(
                connection.Provider,
                () => vault.RevokeConnectionAsync(connection.Id, Reason, ct)
            );

            if (!providerRevocation.CanRevokeAtProvider(connection.Provider))
                ending.RemoveByHand(connection.Provider);
            else if (told)
                ending.EndedAtService(connection.Provider);
            else
                ending.RefusedByService(connection.Provider);

            if (!ended)
                continue;
            ending.ConnectionsRevoked++;
            if (
                connection is
                { Provider: AuthEnums.IntegrationProvider.Discord, ProviderAccountId: { } guildId }
            )
                endedGuilds.Add(guildId);
        }
        return endedGuilds;
    }

    private async Task<bool> TellServiceAsync(
        Guid broadcasterId,
        IntegrationConnectionDto connection,
        CancellationToken ct
    )
    {
        try
        {
            Result told = await providerRevocation.RevokeAtProviderAsync(
                broadcasterId,
                connection.Id,
                connection.Provider,
                ct
            );
            return told.IsSuccess;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not tell {Provider} to end the access", connection.Provider);
            return false;
        }
    }

    private async Task EndDiscordServersAsync(
        Guid broadcasterId,
        HashSet<string> endedGuilds,
        ChannelAccessEnding ending,
        CancellationToken ct
    )
    {
        List<DiscordGuildConnection> links = [];
        await ending.EndAsync(
            AuthEnums.IntegrationProvider.Discord,
            async () =>
            {
                links = await db
                    .DiscordGuildConnections.AsNoTracking()
                    .Where(link => link.BroadcasterId == broadcasterId)
                    .ToListAsync(ct);
                return Result.Success();
            }
        );
        // Unlinking does not take the bot out of the server; only someone who manages that server can.
        if (links.Count > 0)
            ending.RemoveByHand(ChannelAccessParts.DiscordServerMember);
        foreach (DiscordGuildConnection link in links)
        {
            bool ended = await ending.EndAsync(
                AuthEnums.IntegrationProvider.Discord,
                () => discord.DisconnectAsync(broadcasterId, link.Id, ct)
            );
            if (ended && !endedGuilds.Contains(link.GuildId))
                ending.ConnectionsRevoked++;
        }
    }

    private async Task<Result> RevokeAutomationApiTokensAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        List<AutomationApiToken> apiTokens = await db
            .AutomationApiTokens.IgnoreQueryFilters()
            .Where(token =>
                token.BroadcasterId == broadcasterId
                && token.RevokedAt == null
                && token.DeletedAt == null
            )
            .ToListAsync(cancellationToken);
        DateTime revokedAt = clock.GetUtcNow().UtcDateTime;
        foreach (AutomationApiToken apiToken in apiTokens)
            apiToken.RevokedAt = revokedAt;

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private async Task<Result> ClearLegacyServiceTokensAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        List<Service> services = await db
            .Services.Where(s => s.BroadcasterId == broadcasterId)
            .ToListAsync(cancellationToken);
        foreach (Service service in services)
        {
            service.AccessToken = null;
            service.RefreshToken = null;
            service.TokenExpiry = null;
            service.ClientId = null;
            service.ClientSecret = null;
            service.Enabled = false;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
