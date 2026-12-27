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
using NomNomzBot.Domain.Discord.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Discord;

/// <inheritdoc cref="IDiscordLiveRoleService" />
public sealed class DiscordLiveRoleService : IDiscordLiveRoleService
{
    private readonly IApplicationDbContext _db;
    private readonly IDiscordGuildService _guildService;
    private readonly IDiscordBotGateway _gateway;
    private readonly IEventBus _eventBus;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DiscordLiveRoleService> _logger;

    public DiscordLiveRoleService(
        IApplicationDbContext db,
        IDiscordGuildService guildService,
        IDiscordBotGateway gateway,
        IEventBus eventBus,
        TimeProvider timeProvider,
        ILogger<DiscordLiveRoleService> logger
    )
    {
        _db = db;
        _guildService = guildService;
        _gateway = gateway;
        _eventBus = eventBus;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task ApplyForOnlineAsync(
        Guid broadcasterId,
        string dedupeKey,
        CancellationToken ct = default
    )
    {
        // The rule stands on the main channel, whichever platform went live (D1).
        Guid configOwnerId = await ConfigOwner.ResolveAsync(_db, broadcasterId, ct);
        List<DiscordLiveRoleConfig> configs = await _db
            .DiscordLiveRoleConfigs.Where(c => c.BroadcasterId == configOwnerId && c.Enabled)
            .ToListAsync(ct);

        // Idempotent: a duplicate online event for the same stream session is a no-op, not a second call.
        configs.RemoveAll(config =>
            config.IsCurrentlyApplied && config.AppliedDedupeKey == dedupeKey
        );

        foreach (DiscordLiveRoleConfig config in configs)
            await ApplyOneAsync(config, dedupeKey, ct);

        await SaveAndAnnounceAsync(configs, ct);
    }

    public async Task RemoveForOfflineAsync(Guid broadcasterId, CancellationToken ct = default)
    {
        // The channel of this event is left out: its stored live flag can still be true.
        List<Guid> channels = await ConfigOwner.ChannelsOnStreamAsync(_db, broadcasterId, ct);
        List<Guid> otherChannels = [.. channels.Where(id => id != broadcasterId)];
        if (await IsAnyLiveAsync(otherChannels, ct))
            return;

        Guid configOwnerId = channels[0];
        List<DiscordLiveRoleConfig> configs = await _db
            .DiscordLiveRoleConfigs.Where(c =>
                c.BroadcasterId == configOwnerId && c.IsCurrentlyApplied
            )
            .ToListAsync(ct);

        foreach (DiscordLiveRoleConfig config in configs)
            await RemoveOneAsync(config, ct);

        await SaveAndAnnounceAsync(configs, ct);
    }

    public async Task ReconcileStaleAsync(CancellationToken ct = default)
    {
        List<DiscordLiveRoleConfig> applied = await _db
            .DiscordLiveRoleConfigs.Where(c => c.IsCurrentlyApplied)
            .ToListAsync(ct);

        List<DiscordLiveRoleConfig> stale = [];
        foreach (DiscordLiveRoleConfig config in applied)
        {
            List<Guid> channels = await ConfigOwner.ChannelsRunningAsync(
                _db,
                config.BroadcasterId,
                ct
            );
            if (!await IsAnyLiveAsync(channels, ct))
                stale.Add(config);
        }

        foreach (DiscordLiveRoleConfig config in stale)
        {
            _logger.LogWarning(
                "Discord live-role reconciliation: role {RoleId} was left applied for {BroadcasterId} "
                    + "with the channel offline — clearing it (missed offline event).",
                config.RoleId,
                config.BroadcasterId
            );
            await RemoveOneAsync(config, ct);
        }

        await SaveAndAnnounceAsync(stale, ct);
    }

    private Task<bool> IsAnyLiveAsync(List<Guid> channelIds, CancellationToken ct) =>
        _db.Channels.AnyAsync(c => channelIds.Contains(c.Id) && c.IsLive, ct);

    private async Task ApplyOneAsync(
        DiscordLiveRoleConfig config,
        string dedupeKey,
        CancellationToken ct
    )
    {
        DiscordGuildConnection? connection = await FindActiveConnectionAsync(
            config.BroadcasterId,
            config.GuildConnectionId,
            ct
        );
        if (connection is null)
        {
            // No accepted link (or it was revoked) — this is the tenant-isolation gate: a channel can
            // never drive a role in a guild it has no active both-opt-in link to.
            _logger.LogWarning(
                "Discord live-role apply skipped for {BroadcasterId}: guild connection {ConnectionId} is not active.",
                config.BroadcasterId,
                config.GuildConnectionId
            );
            return;
        }

        Result added = await _gateway.ValidateRoleAssignableAsync(
            config.BroadcasterId,
            connection.GuildId,
            config.RoleId,
            ct
        );
        if (added.IsSuccess)
            added = await _gateway.AddMemberRoleAsync(
                config.BroadcasterId,
                connection.GuildId,
                config.DiscordMemberId,
                config.RoleId,
                ct
            );
        if (added.IsFailure)
        {
            RecordFailure(config, connection.GuildId, "add", added);
            return;
        }

        config.IsCurrentlyApplied = true;
        config.AppliedDedupeKey = dedupeKey;
        ClearFailure(config);
    }

    /// <summary>Keeps the reason on the rule, so the Discord page and Action required can show it.</summary>
    private void RecordFailure(
        DiscordLiveRoleConfig config,
        string guildId,
        string change,
        Result failure
    )
    {
        _logger.LogWarning(
            "Discord live-role {Change} failed for {BroadcasterId} (guild {GuildId}, role {RoleId}): "
                + "{ErrorCode} — {ErrorMessage}",
            change,
            config.BroadcasterId,
            guildId,
            config.RoleId,
            failure.ErrorCode,
            failure.ErrorMessage
        );
        config.LastErrorCode = failure.ErrorCode ?? "DISCORD_ERROR";
        config.LastError = failure.ErrorMessage;
        config.LastErrorAt = _timeProvider.GetUtcNow().UtcDateTime;
    }

    private static void ClearFailure(DiscordLiveRoleConfig config)
    {
        config.LastErrorCode = null;
        config.LastError = null;
        config.LastErrorAt = null;
    }

    private async Task SaveAndAnnounceAsync(
        List<DiscordLiveRoleConfig> configs,
        CancellationToken ct
    )
    {
        if (configs.Count == 0)
            return;

        await _db.SaveChangesAsync(ct);
        foreach (DiscordLiveRoleConfig config in configs)
            await DiscordConfigChangePublisher.PublishAsync(
                _eventBus,
                config.BroadcasterId,
                config.Id,
                "updated",
                ct
            );
    }

    private async Task RemoveOneAsync(DiscordLiveRoleConfig config, CancellationToken ct)
    {
        DiscordGuildConnection? connection = await _db.DiscordGuildConnections.FirstOrDefaultAsync(
            c => c.Id == config.GuildConnectionId && c.BroadcasterId == config.BroadcasterId,
            ct
        );
        if (connection is null)
        {
            // The link itself is gone (unlinked/disconnected) — nothing left to remove the role from via this
            // path; clear local state so we stop trying.
            config.IsCurrentlyApplied = false;
            config.AppliedDedupeKey = null;
            return;
        }

        Result removed = await _gateway.RemoveMemberRoleAsync(
            config.BroadcasterId,
            connection.GuildId,
            config.DiscordMemberId,
            config.RoleId,
            ct
        );
        if (removed.IsFailure && removed.ErrorCode != "DISCORD_NOT_FOUND")
        {
            // Leave IsCurrentlyApplied = true so the next offline/reconcile pass retries the removal.
            RecordFailure(config, connection.GuildId, "remove", removed);
            return;
        }

        config.IsCurrentlyApplied = false;
        config.AppliedDedupeKey = null;
        ClearFailure(config);
    }

    private async Task<DiscordGuildConnection?> FindActiveConnectionAsync(
        Guid broadcasterId,
        Guid connectionId,
        CancellationToken ct
    )
    {
        Result<bool> active = await _guildService.IsLinkActiveAsync(
            broadcasterId,
            connectionId,
            ct
        );
        if (active.IsFailure || !active.Value)
            return null;

        return await _db.DiscordGuildConnections.FirstOrDefaultAsync(
            c => c.Id == connectionId && c.BroadcasterId == broadcasterId,
            ct
        );
    }
}
