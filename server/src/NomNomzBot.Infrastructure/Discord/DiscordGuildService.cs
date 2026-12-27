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
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Discord;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Domain.Discord.Entities;
using NomNomzBot.Domain.Discord.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Discord;

/// <summary>
/// The both-opt-in handshake + connection lifecycle (discord.md §3.1). The bot OAuth token is custodied through
/// <see cref="IIntegrationTokenVault"/> only — this service never writes a plaintext token column. A link is
/// active only when the server admin approved AND the streamer enabled it; crossing into that state publishes
/// <see cref="DiscordGuildLinkedEvent"/>, leaving it publishes <see cref="DiscordGuildUnlinkedEvent"/>.
/// </summary>
public sealed class DiscordGuildService : IDiscordGuildService
{
    private const string Provider = "discord";
    private const string Approved = "approved";
    private const string Pending = "pending";
    private const string Revoked = "revoked";

    private readonly IApplicationDbContext _db;
    private readonly IIntegrationTokenVault _vault;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IEventBus _eventBus;
    private readonly TimeProvider _timeProvider;
    private readonly IPipelineStepReferenceScanner _stepReferences;
    private readonly IProviderTokenRevocationService _providerRevocation;
    private readonly IDiscordBotGateway _gateway;
    private readonly ILogger<DiscordGuildService> _logger;

    public DiscordGuildService(
        IApplicationDbContext db,
        IIntegrationTokenVault vault,
        IUnitOfWork unitOfWork,
        IEventBus eventBus,
        TimeProvider timeProvider,
        IPipelineStepReferenceScanner stepReferences,
        IProviderTokenRevocationService providerRevocation,
        IDiscordBotGateway gateway,
        ILogger<DiscordGuildService> logger
    )
    {
        _providerRevocation = providerRevocation;
        _gateway = gateway;
        _logger = logger;
        _db = db;
        _vault = vault;
        _unitOfWork = unitOfWork;
        _eventBus = eventBus;
        _timeProvider = timeProvider;
        _stepReferences = stepReferences;
    }

    public async Task<Result<IReadOnlyList<DiscordGuildConnectionDto>>> GetConnectionsAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        List<DiscordGuildConnection> connections = await _db
            .DiscordGuildConnections.Where(c => c.BroadcasterId == broadcasterId)
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync(ct);

        IReadOnlyList<DiscordGuildConnectionDto> dtos = [.. connections.Select(ToDto)];
        return Result.Success(dtos);
    }

    public async Task<Result<DiscordGuildConnectionDto>> GetConnectionAsync(
        Guid broadcasterId,
        Guid connectionId,
        CancellationToken ct = default
    )
    {
        DiscordGuildConnection? connection = await FindAsync(broadcasterId, connectionId, ct);
        return (connection is null) switch
        {
            true => Errors.NotFound<DiscordGuildConnectionDto>(
                "Discord connection",
                connectionId.ToString()
            ),
            false => Result.Success(ToDto(connection)),
        };
    }

    public async Task<Result<DiscordGuildConnectionDto>> UpsertFromOAuthAsync(
        Guid broadcasterId,
        DiscordGuildOAuthResult oauth,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(oauth.GuildId))
            return Result.Failure<DiscordGuildConnectionDto>(
                "The Discord authorization did not return a guild.",
                "VALIDATION_FAILED"
            );

        string? twitchChannelId = await _db
            .Channels.Where(c => c.Id == broadcasterId)
            .Select(c => c.TwitchChannelId)
            .FirstOrDefaultAsync(ct);
        bool channelExists = await _db.Channels.AnyAsync(c => c.Id == broadcasterId, ct);
        if (!channelExists)
            return Errors.ChannelNotFound<DiscordGuildConnectionDto>(broadcasterId.ToString());

        // The installer's Discord id is kept only when Discord's own Twitch link says they are the streamer.
        string? streamerDiscordUserId = (
            oauth.LinkedTwitchIds is null
            || (twitchChannelId is not null && oauth.LinkedTwitchIds.Contains(twitchChannelId))
        ) switch
        {
            true => oauth.InstalledByDiscordUserId,
            false => null,
        };

        // Retriable unit (Npgsql's retrying strategy rejects a bare Begin/Commit); the guild-linked event
        // publishes after the commit, so a retried attempt cannot announce a link twice.
        Result<(DiscordGuildConnection Connection, bool WasActive)> linked =
            await _unitOfWork.ExecuteInTransactionAsync(
                async token =>
                {
                    // Soft-deleted rows included: a server that was disconnected keeps its (channel, server) row,
                    // and adding the bot again brings that row back instead of inserting a second one.
                    DiscordGuildConnection? connection = await _db
                        .DiscordGuildConnections.IgnoreQueryFilters()
                        .FirstOrDefaultAsync(
                            c => c.BroadcasterId == broadcasterId && c.GuildId == oauth.GuildId,
                            token
                        );

                    bool wasActive =
                        connection is not null
                        && connection.DeletedAt is null
                        && IsActive(connection);
                    DateTime now = _timeProvider.GetUtcNow().UtcDateTime;

                    if (connection is null)
                    {
                        connection = new()
                        {
                            Id = Guid.CreateVersion7(),
                            BroadcasterId = broadcasterId,
                            GuildId = oauth.GuildId,
                        };
                        _db.DiscordGuildConnections.Add(connection);
                    }

                    connection.DeletedAt = null;
                    connection.DeletedBy = null;
                    connection.GuildName = oauth.GuildName ?? connection.GuildName;
                    connection.BotInstalled = true;
                    // The OAuth bot-install carries the server admin's approval implicitly (they
                    // authorized the install).
                    connection.ServerConsentStatus = Approved;
                    connection.ApprovedByDiscordUserId =
                        streamerDiscordUserId ?? connection.ApprovedByDiscordUserId;
                    connection.ApprovedAt ??= now;

                    await _unitOfWork.SaveChangesAsync(token);

                    // Vault the bot OAuth token (no plaintext column). The connection upsert is
                    // idempotent on (BroadcasterId, Provider="discord", ProviderAccountId=GuildId).
                    Result<IntegrationConnectionDto> vaultConnection =
                        await _vault.UpsertConnectionAsync(
                            new(
                                broadcasterId,
                                Provider,
                                oauth.GuildId,
                                oauth.GuildName,
                                oauth.Scopes,
                                ClientId: null,
                                IsByok: false,
                                ConnectedByUserId: null,
                                SettingsJson: null
                            ),
                            token
                        );
                    if (vaultConnection.IsFailure)
                        return Result.Failure<(DiscordGuildConnection, bool)>(
                            vaultConnection.ErrorMessage,
                            vaultConnection.ErrorCode
                        );

                    Result storeTokens = await _vault.StoreTokensAsync(
                        vaultConnection.Value.Id,
                        new(oauth.AccessToken, oauth.RefreshToken, AppToken: null, oauth.ExpiresAt),
                        oauth.Scopes,
                        token
                    );
                    if (storeTokens.IsFailure)
                        return Result.Failure<(DiscordGuildConnection, bool)>(
                            storeTokens.ErrorMessage,
                            storeTokens.ErrorCode
                        );

                    return Result.Success((connection, wasActive));
                },
                ct,
                shouldCommit: link => link.IsSuccess
            );

        if (linked.IsFailure)
            return Result.Failure<DiscordGuildConnectionDto>(linked.ErrorMessage, linked.ErrorCode);

        (DiscordGuildConnection stored, bool wasActiveBefore) = linked.Value;
        if (!wasActiveBefore && IsActive(stored))
            await PublishLinkedAsync(stored, ct);

        await DisconnectReplacedAsync(broadcasterId, stored.Id, ct);

        return Result.Success(ToDto(stored));
    }

    /// <summary>
    /// A channel posts to one server: the page shows only the newest, so an older link would keep posting with
    /// no way to reach its rules. The older token is not revoked at Discord, because Discord ends every token
    /// of that authorization with it, the one just granted included; the vault still destroys our copy.
    /// </summary>
    private async Task DisconnectReplacedAsync(
        Guid broadcasterId,
        Guid keptConnectionId,
        CancellationToken ct
    )
    {
        List<DiscordGuildConnection> replaced = await _db
            .DiscordGuildConnections.Where(c =>
                c.BroadcasterId == broadcasterId && c.Id != keptConnectionId
            )
            .ToListAsync(ct);

        foreach (DiscordGuildConnection connection in replaced)
            await RemoveLinkAsync(connection, revokeAtProvider: false, ct);
    }

    public async Task<Result> RevokeServerConsentAsync(
        Guid broadcasterId,
        Guid connectionId,
        CancellationToken ct = default
    )
    {
        DiscordGuildConnection? connection = await FindAsync(broadcasterId, connectionId, ct);
        if (connection is null)
            return Errors.NotFound<object>("Discord connection", connectionId.ToString());

        bool wasActive = IsActive(connection);
        connection.ServerConsentStatus = Revoked;
        await _db.SaveChangesAsync(ct);

        if (wasActive)
            await PublishUnlinkedAsync(connection, "server_revoked", ct);

        return Result.Success();
    }

    public async Task<Result> SetStreamerEnabledAsync(
        Guid broadcasterId,
        Guid connectionId,
        bool enabled,
        CancellationToken ct = default
    )
    {
        DiscordGuildConnection? connection = await FindAsync(broadcasterId, connectionId, ct);
        if (connection is null)
            return Errors.NotFound<object>("Discord connection", connectionId.ToString());

        bool wasActive = IsActive(connection);
        connection.StreamerEnabled = enabled;
        await _db.SaveChangesAsync(ct);

        bool isActive = IsActive(connection);
        if (!wasActive && isActive)
            await PublishLinkedAsync(connection, ct);
        else if (wasActive && !isActive)
            await PublishUnlinkedAsync(connection, "streamer_disabled", ct);

        return Result.Success();
    }

    public async Task<Result> SetPostLiveMembersAsync(
        Guid broadcasterId,
        Guid connectionId,
        bool enabled,
        CancellationToken ct = default
    )
    {
        DiscordGuildConnection? connection = await FindAsync(broadcasterId, connectionId, ct);
        if (connection is null)
            return Errors.NotFound<object>("Discord connection", connectionId.ToString());

        connection.PostLiveMembers = enabled;
        await _db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result> DisconnectAsync(
        Guid broadcasterId,
        Guid connectionId,
        CancellationToken ct = default
    )
    {
        DiscordGuildConnection? connection = await FindAsync(broadcasterId, connectionId, ct);
        if (connection is null)
            return Result.Success(); // idempotent

        await RemoveLinkAsync(connection, revokeAtProvider: true, ct);
        return Result.Success();
    }

    private async Task RemoveLinkAsync(
        DiscordGuildConnection connection,
        bool revokeAtProvider,
        CancellationToken ct
    )
    {
        // First, while the vault still lets the bot act in this server.
        await TakeBackLiveRolesAsync(connection, ct);
        await RevokeStoredTokenAsync(
            connection.BroadcasterId,
            connection.GuildId,
            revokeAtProvider,
            ct
        );
        await _unitOfWork.ExecuteInTransactionAsync(
            token => DeleteLinkRowsAsync(connection, token),
            ct
        );

        await PublishUnlinkedAsync(connection, "disconnected", ct);
    }

    /// <summary>Soft-deletes the link and all that hangs on it (the interceptor stamps DeletedAt).</summary>
    private async Task DeleteLinkRowsAsync(DiscordGuildConnection connection, CancellationToken ct)
    {
        List<DiscordNotificationConfig> configs = await _db
            .DiscordNotificationConfigs.Where(c => c.GuildConnectionId == connection.Id)
            .ToListAsync(ct);
        _db.DiscordNotificationConfigs.RemoveRange(configs);

        List<DiscordNotificationRole> roles = await _db
            .DiscordNotificationRoles.Where(r => r.GuildConnectionId == connection.Id)
            .ToListAsync(ct);
        _db.DiscordNotificationRoles.RemoveRange(roles);

        List<DiscordLiveRoleConfig> liveRoles = await _db
            .DiscordLiveRoleConfigs.Where(c => c.GuildConnectionId == connection.Id)
            .ToListAsync(ct);
        _db.DiscordLiveRoleConfigs.RemoveRange(liveRoles);

        _db.DiscordGuildConnections.Remove(connection);
        await _unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Nothing takes a live role back once the link is gone, so it comes off now. A refusal from Discord is
    /// logged and never blocks the disconnect.
    /// </summary>
    private async Task TakeBackLiveRolesAsync(
        DiscordGuildConnection connection,
        CancellationToken ct
    )
    {
        List<DiscordLiveRoleConfig> applied = await _db
            .DiscordLiveRoleConfigs.Where(c =>
                c.GuildConnectionId == connection.Id && c.IsCurrentlyApplied
            )
            .ToListAsync(ct);

        foreach (DiscordLiveRoleConfig config in applied)
        {
            Result removed = await _gateway.RemoveMemberRoleAsync(
                connection.BroadcasterId,
                connection.GuildId,
                config.DiscordMemberId,
                config.RoleId,
                ct
            );
            if (removed.IsFailure)
                _logger.LogWarning(
                    "Discord live-role remove on disconnect failed for {BroadcasterId} (guild {GuildId}, "
                        + "role {RoleId}): {ErrorCode} — {ErrorMessage}",
                    connection.BroadcasterId,
                    connection.GuildId,
                    config.RoleId,
                    removed.ErrorCode,
                    removed.ErrorMessage
                );
        }
    }

    /// <summary>
    /// Runs before the transaction: the revoke is announced to handlers that write on their own connection, and
    /// SQLite would make them wait for this one until they give up.
    /// </summary>
    private async Task RevokeStoredTokenAsync(
        Guid broadcasterId,
        string guildId,
        bool revokeAtProvider,
        CancellationToken ct
    )
    {
        Guid? storedId = await _db
            .IntegrationConnections.IgnoreQueryFilters()
            .Where(c =>
                c.BroadcasterId == broadcasterId
                && c.Provider == Provider
                && c.ProviderAccountId == guildId
                && c.Status != AuthEnums.IntegrationStatus.Revoked
            )
            .Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync(ct);
        if (storedId is not { } id)
            return;

        // Discord revokes the bot token too; a refusal is logged there and never blocks this removal.
        if (revokeAtProvider)
            await _providerRevocation.RevokeAtProviderAsync(broadcasterId, id, Provider, ct);
        await _vault.RevokeConnectionAsync(id, "discord_disconnected", ct);
    }

    public async Task<Result<bool>> IsLinkActiveAsync(
        Guid broadcasterId,
        Guid connectionId,
        CancellationToken ct = default
    )
    {
        DiscordGuildConnection? connection = await FindAsync(broadcasterId, connectionId, ct);
        return connection is null ? Result.Success(false) : Result.Success(IsActive(connection));
    }

    // ─── Helpers ─────────────────────────────────────────────────────────────

    private Task<DiscordGuildConnection?> FindAsync(
        Guid broadcasterId,
        Guid connectionId,
        CancellationToken ct
    ) =>
        _db.DiscordGuildConnections.FirstOrDefaultAsync(
            c => c.Id == connectionId && c.BroadcasterId == broadcasterId,
            ct
        );

    private static bool IsActive(DiscordGuildConnection c) =>
        c is { ServerConsentStatus: Approved, StreamerEnabled: true, DeletedAt: null };

    private Task PublishLinkedAsync(DiscordGuildConnection c, CancellationToken ct) =>
        _eventBus.PublishAsync(
            new DiscordGuildLinkedEvent
            {
                BroadcasterId = c.BroadcasterId,
                GuildConnectionId = c.Id,
                GuildId = c.GuildId,
                GuildName = c.GuildName ?? string.Empty,
            },
            ct
        );

    private Task PublishUnlinkedAsync(
        DiscordGuildConnection c,
        string reason,
        CancellationToken ct
    ) =>
        _eventBus.PublishAsync(
            new DiscordGuildUnlinkedEvent
            {
                BroadcasterId = c.BroadcasterId,
                GuildConnectionId = c.Id,
                GuildId = c.GuildId,
                Reason = reason,
            },
            ct
        );

    private static DiscordGuildConnectionDto ToDto(DiscordGuildConnection c) =>
        new(
            c.Id,
            c.BroadcasterId,
            c.GuildId,
            c.GuildName,
            c.BotInstalled,
            c.ServerConsentStatus,
            c.ApprovedByDiscordUserId,
            c.ApprovedAt,
            c.StreamerEnabled,
            IsActive(c),
            c.CreatedAt,
            c.UpdatedAt,
            c.PostLiveMembers
        );

    /// <summary>
    /// Counts what STOPS WORKING on disconnect, not just the rows removed: the notification rules and role
    /// buttons cascade with the connection, and every Discord pipeline step loses its destination.
    /// </summary>
    public async Task<Result<BlastRadiusDto>> GetDisconnectBlastRadiusAsync(
        Guid broadcasterId,
        Guid connectionId,
        CancellationToken ct = default
    )
    {
        DiscordGuildConnection? connection = await FindAsync(broadcasterId, connectionId, ct);
        if (connection is null)
            return Result<BlastRadiusDto>.Failure(
                $"Discord connection '{connectionId}' was not found.",
                "NOT_FOUND"
            );

        int rules = await _db.DiscordNotificationConfigs.CountAsync(
            config => config.GuildConnectionId == connectionId,
            ct
        );
        int roleButtons = await _db.DiscordNotificationRoles.CountAsync(
            role => role.GuildConnectionId == connectionId,
            ct
        );

        int liveRoles = await _db.DiscordLiveRoleConfigs.CountAsync(
            role => role.GuildConnectionId == connectionId,
            ct
        );

        Result<PipelineStepReferenceScan> scan = await _stepReferences.CountByActionTypesAsync(
            broadcasterId,
            DiscordPostingActionTypes.All,
            ct
        );
        if (scan.IsFailure)
            return Result<BlastRadiusDto>.Failure(
                scan.ErrorMessage ?? "The reference scan failed.",
                scan.ErrorCode ?? "SCAN_FAILED"
            );

        List<BlastRadiusCategoryDto> categories = [];
        if (rules > 0)
            categories.Add(
                new BlastRadiusCategoryDto(
                    BlastRadiusCategoryKeys.DiscordNotificationRules,
                    rules,
                    []
                )
            );
        if (roleButtons > 0)
            categories.Add(
                new BlastRadiusCategoryDto(
                    BlastRadiusCategoryKeys.DiscordRoleButtons,
                    roleButtons,
                    []
                )
            );
        if (liveRoles > 0)
            categories.Add(
                new BlastRadiusCategoryDto(BlastRadiusCategoryKeys.DiscordLiveRoles, liveRoles, [])
            );
        if (scan.Value.MatchCount > 0)
            categories.Add(
                new BlastRadiusCategoryDto(
                    BlastRadiusCategoryKeys.PipelineSteps,
                    scan.Value.MatchCount,
                    scan.Value.PipelineNames
                )
            );

        return Result<BlastRadiusDto>.Success(new BlastRadiusDto(categories, scan.Value.IsMinimum));
    }
}
