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
using NomNomzBot.Domain.Discord.Entities;
using NomNomzBot.Domain.Discord.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Discord;

/// <summary>
/// Self-assign notify roles + member opt-in management (discord.md §3.3). The button is posted and opt-in/out
/// roles are pushed into the guild through <see cref="IDiscordBotGateway"/>; opt-in changes publish
/// <see cref="DiscordMemberOptInChangedEvent"/>.
/// </summary>
public sealed class DiscordNotificationRoleService : IDiscordNotificationRoleService
{
    private const string ButtonLabel = "Notify me";

    private readonly IApplicationDbContext _db;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDiscordBotGateway _gateway;
    private readonly IEventBus _eventBus;
    private readonly TimeProvider _timeProvider;
    private readonly IDiscordInteractionVerifier _interactions;

    public DiscordNotificationRoleService(
        IApplicationDbContext db,
        IUnitOfWork unitOfWork,
        IDiscordBotGateway gateway,
        IEventBus eventBus,
        TimeProvider timeProvider,
        IDiscordInteractionVerifier interactions
    )
    {
        _interactions = interactions;
        _db = db;
        _unitOfWork = unitOfWork;
        _gateway = gateway;
        _eventBus = eventBus;
        _timeProvider = timeProvider;
    }

    public async Task<Result<IReadOnlyList<DiscordNotificationRoleDto>>> GetRolesAsync(
        Guid broadcasterId,
        Guid connectionId,
        CancellationToken ct = default
    )
    {
        List<DiscordNotificationRole> roles = await _db
            .DiscordNotificationRoles.Where(r =>
                r.BroadcasterId == broadcasterId && r.GuildConnectionId == connectionId
            )
            .OrderBy(r => r.RoleName)
            .ToListAsync(ct);

        // Live opt-in counts (active opt-ins = OptedOutAt is null) per role, in one grouped query.
        List<Guid> roleIds = [.. roles.Select(r => r.Id)];
        Dictionary<Guid, int> counts = await _db
            .DiscordMemberOptIns.Where(o =>
                roleIds.Contains(o.NotificationRoleId) && o.OptedOutAt == null
            )
            .GroupBy(o => o.NotificationRoleId)
            .Select(g => new { RoleId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.RoleId, g => g.Count, ct);

        IReadOnlyList<DiscordNotificationRoleDto> dtos =
        [
            .. roles.Select(r => ToDto(r, counts.GetValueOrDefault(r.Id))),
        ];
        return Result.Success(dtos);
    }

    public async Task<Result<Guid>> FindRoleIdAsync(
        Guid broadcasterId,
        string guildId,
        string discordRoleId,
        CancellationToken ct = default
    )
    {
        DiscordGuildConnection? link = await _db.DiscordGuildConnections.FirstOrDefaultAsync(
            connection =>
                connection.BroadcasterId == broadcasterId && connection.GuildId == guildId,
            ct
        );
        Result active = DiscordLinkState.RequireActive(link);
        if (link is null || active.IsFailure)
            return Result.Failure<Guid>(active.ErrorMessage, active.ErrorCode);

        DiscordNotificationRole? role = await _db.DiscordNotificationRoles.FirstOrDefaultAsync(
            candidate =>
                candidate.BroadcasterId == broadcasterId
                && candidate.GuildConnectionId == link.Id
                && candidate.DiscordRoleId == discordRoleId,
            ct
        );
        return role switch
        {
            null => Result.Failure<Guid>(
                "That Discord role is not on your Discord page yet. Add it there as a role viewers can pick.",
                "NOT_FOUND"
            ),
            _ => Result.Success(role.Id),
        };
    }

    public async Task<Result<DiscordNotificationRoleDto>> CreateRoleAsync(
        Guid broadcasterId,
        Guid connectionId,
        CreateDiscordNotificationRoleRequest request,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(request.DiscordRoleId))
            return Result.Failure<DiscordNotificationRoleDto>(
                "A Discord role id is required.",
                "VALIDATION_FAILED"
            );

        bool connectionExists = await _db.DiscordGuildConnections.AnyAsync(
            c => c.Id == connectionId && c.BroadcasterId == broadcasterId,
            ct
        );
        if (!connectionExists)
            return Errors.NotFound<DiscordNotificationRoleDto>(
                "Discord connection",
                connectionId.ToString()
            );

        // One Discord role serves one purpose: the role the streamer wears while live is not also a pick-a-role.
        bool isLiveRole = await _db.DiscordLiveRoleConfigs.AnyAsync(
            c => c.GuildConnectionId == connectionId && c.RoleId == request.DiscordRoleId.Trim(),
            ct
        );
        if (isLiveRole)
            return Result.Failure<DiscordNotificationRoleDto>(
                "That Discord role is already the role you get while live. Pick another role for viewers.",
                "ROLE_IN_USE_AS_LIVE_ROLE"
            );

        // Removed roles included: the unique index still counts them, so adding one again revives its row.
        string discordRoleId = request.DiscordRoleId.Trim();
        DiscordNotificationRole? row = await _db
            .DiscordNotificationRoles.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                r =>
                    r.BroadcasterId == broadcasterId
                    && r.GuildConnectionId == connectionId
                    && r.DiscordRoleId == discordRoleId,
                ct
            );
        if (row is { DeletedAt: null })
            return Result.Failure<DiscordNotificationRoleDto>(
                "That Discord role is already registered for this connection.",
                "ALREADY_EXISTS"
            );

        DiscordNotificationRole role =
            row
            ?? new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = broadcasterId,
                GuildConnectionId = connectionId,
                DiscordRoleId = discordRoleId,
            };
        role.DeletedAt = null;
        role.DeletedBy = null;
        role.RoleName = request.RoleName?.Trim();
        role.SelfAssignEnabled = request.SelfAssignEnabled;
        role.DmEnabled = request.DmEnabled;
        role.ButtonMessageId = null;
        role.ButtonChannelId = null;

        if (row is null)
            _db.DiscordNotificationRoles.Add(role);
        await _unitOfWork.SaveChangesAsync(ct);

        return Result.Success(ToDto(role, 0));
    }

    public async Task<Result<DiscordNotificationRoleDto>> UpdateRoleAsync(
        Guid broadcasterId,
        Guid roleId,
        UpdateDiscordNotificationRoleRequest request,
        CancellationToken ct = default
    )
    {
        DiscordNotificationRole? role = await FindAsync(broadcasterId, roleId, ct);
        if (role is null)
            return Errors.NotFound<DiscordNotificationRoleDto>("Discord role", roleId.ToString());

        role.RoleName = request.RoleName?.Trim();
        role.SelfAssignEnabled = request.SelfAssignEnabled;
        role.DmEnabled = request.DmEnabled;
        await _db.SaveChangesAsync(ct);

        int count = await ActiveOptInCountAsync(roleId, ct);
        return Result.Success(ToDto(role, count));
    }

    public async Task<Result> DeleteRoleAsync(
        Guid broadcasterId,
        Guid roleId,
        CancellationToken ct = default
    )
    {
        DiscordNotificationRole? role = await FindAsync(broadcasterId, roleId, ct);
        if (role is null)
            return Errors.NotFound<object>("Discord role", roleId.ToString());

        await _unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                // Null the FK on any config that pinged this role (FK is nullable) — same transaction.
                List<DiscordNotificationConfig> referencing = await _db
                    .DiscordNotificationConfigs.Where(c => c.PingRoleId == roleId)
                    .ToListAsync(token);
                foreach (DiscordNotificationConfig config in referencing)
                    config.PingRoleId = null;

                _db.DiscordNotificationRoles.Remove(role); // soft-delete via interceptor
                await _unitOfWork.SaveChangesAsync(token);
            },
            ct
        );

        return Result.Success();
    }

    public async Task<Result<DiscordNotificationRoleDto>> PostOptInButtonAsync(
        Guid broadcasterId,
        Guid roleId,
        string buttonChannelId,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(buttonChannelId))
            return Result.Failure<DiscordNotificationRoleDto>(
                "A button channel id is required.",
                "VALIDATION_FAILED"
            );

        DiscordNotificationRole? role = await FindAsync(broadcasterId, roleId, ct);
        if (role is null)
            return Errors.NotFound<DiscordNotificationRoleDto>("Discord role", roleId.ToString());

        Result active = await RequireActiveLinkAsync(role, ct);
        if (active.IsFailure)
            return Result.Failure<DiscordNotificationRoleDto>(
                active.ErrorMessage,
                active.ErrorCode
            );

        // Without the key the bot refuses every click, so a posted button would be dead.
        if (!_interactions.IsConfigured)
            return Result.Failure<DiscordNotificationRoleDto>(
                "This server has no Discord public key, so a button cannot work. Set Discord:PublicKey "
                    + "(or DISCORD_PUBLIC_KEY) to the public key from the Discord Developer Portal.",
                "DISCORD_PUBLIC_KEY_NOT_CONFIGURED"
            );

        string targetChannelId = buttonChannelId.Trim();
        Result onOwnServer = await DiscordServerMembership.RequireChannelAsync(
            _db,
            _gateway,
            broadcasterId,
            role.GuildConnectionId,
            targetChannelId,
            ct
        );
        if (onOwnServer.IsFailure)
            return Result.Failure<DiscordNotificationRoleDto>(
                onOwnServer.ErrorMessage,
                onOwnServer.ErrorCode
            );

        string roleLabel = role.RoleName is null ? ButtonLabel : $"Notify me — {role.RoleName}";
        Result<string> posted = await _gateway.PostButtonMessageAsync(
            broadcasterId,
            targetChannelId,
            new($"Click to toggle the **{role.RoleName ?? "notify"}** role.", role.Id, roleLabel),
            ct
        );
        if (posted.IsFailure)
            return Result.Failure<DiscordNotificationRoleDto>(
                posted.ErrorMessage,
                posted.ErrorCode
            );

        role.ButtonChannelId = targetChannelId;
        role.ButtonMessageId = posted.Value;
        await _db.SaveChangesAsync(ct);

        int count = await ActiveOptInCountAsync(roleId, ct);
        return Result.Success(ToDto(role, count));
    }

    public async Task<Result> OptInMemberAsync(
        Guid broadcasterId,
        Guid roleId,
        string discordMemberId,
        string source,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(discordMemberId))
            return Errors.ValidationFailed("A Discord member id is required.");

        DiscordNotificationRole? role = await FindAsync(broadcasterId, roleId, ct);
        if (role is null)
            return Errors.NotFound<object>("Discord role", roleId.ToString());

        Result active = await RequireActiveLinkAsync(role, ct);
        if (active.IsFailure)
            return active;

        // An opted-in person gets direct messages, so a stranger must never be recorded.
        Result onOwnServer = await DiscordServerMembership.RequireMemberAsync(
            _db,
            _gateway,
            broadcasterId,
            role.GuildConnectionId,
            discordMemberId,
            ct
        );
        if (onOwnServer.IsFailure)
            return onOwnServer;

        DateTime now = _timeProvider.GetUtcNow().UtcDateTime;
        DiscordMemberOptIn? optIn = await _db.DiscordMemberOptIns.FirstOrDefaultAsync(
            o => o.NotificationRoleId == roleId && o.DiscordMemberId == discordMemberId,
            ct
        );

        if (optIn is null)
        {
            optIn = new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = broadcasterId,
                NotificationRoleId = roleId,
                DiscordMemberId = discordMemberId,
                OptInSource = source,
                OptedInAt = now,
            };
            _db.DiscordMemberOptIns.Add(optIn);
        }
        else
        {
            optIn.OptInSource = source;
            optIn.OptedInAt = now;
            optIn.OptedOutAt = null;
        }

        await _db.SaveChangesAsync(ct);

        // Push the role into the guild (best-effort — the opt-in is recorded regardless).
        Result roleAdded = await _gateway.AddMemberRoleAsync(
            broadcasterId,
            await GuildIdAsync(role.GuildConnectionId, ct),
            discordMemberId,
            role.DiscordRoleId,
            ct
        );
        if (roleAdded.IsFailure)
            return roleAdded;

        await _eventBus.PublishAsync(
            new DiscordMemberOptInChangedEvent
            {
                BroadcasterId = broadcasterId,
                NotificationRoleId = roleId,
                DiscordMemberId = discordMemberId,
                OptedIn = true,
                Source = source,
            },
            ct
        );

        return Result.Success();
    }

    public async Task<Result> OptOutMemberAsync(
        Guid broadcasterId,
        Guid roleId,
        string discordMemberId,
        string source,
        CancellationToken ct = default
    )
    {
        DiscordNotificationRole? role = await FindAsync(broadcasterId, roleId, ct);
        if (role is null)
            return Errors.NotFound<object>("Discord role", roleId.ToString());

        DiscordMemberOptIn? optIn = await _db.DiscordMemberOptIns.FirstOrDefaultAsync(
            o => o.NotificationRoleId == roleId && o.DiscordMemberId == discordMemberId,
            ct
        );
        if (optIn is null)
            return Errors.NotFound<object>("Discord opt-in", discordMemberId);

        optIn.OptedOutAt = _timeProvider.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(ct);

        Result roleRemoved = await _gateway.RemoveMemberRoleAsync(
            broadcasterId,
            await GuildIdAsync(role.GuildConnectionId, ct),
            discordMemberId,
            role.DiscordRoleId,
            ct
        );
        if (roleRemoved.IsFailure)
            return roleRemoved;

        await _eventBus.PublishAsync(
            new DiscordMemberOptInChangedEvent
            {
                BroadcasterId = broadcasterId,
                NotificationRoleId = roleId,
                DiscordMemberId = discordMemberId,
                OptedIn = false,
                Source = source,
            },
            ct
        );

        return Result.Success();
    }

    // ─── Helpers ─────────────────────────────────────────────────────────────

    private Task<DiscordNotificationRole?> FindAsync(
        Guid broadcasterId,
        Guid roleId,
        CancellationToken ct
    ) =>
        _db.DiscordNotificationRoles.FirstOrDefaultAsync(
            r => r.Id == roleId && r.BroadcasterId == broadcasterId,
            ct
        );

    private async Task<Result> RequireActiveLinkAsync(
        DiscordNotificationRole role,
        CancellationToken ct
    ) =>
        DiscordLinkState.RequireActive(
            await _db.DiscordGuildConnections.FirstOrDefaultAsync(
                connection =>
                    connection.Id == role.GuildConnectionId
                    && connection.BroadcasterId == role.BroadcasterId,
                ct
            )
        );

    private Task<int> ActiveOptInCountAsync(Guid roleId, CancellationToken ct) =>
        _db.DiscordMemberOptIns.CountAsync(
            o => o.NotificationRoleId == roleId && o.OptedOutAt == null,
            ct
        );

    private async Task<string> GuildIdAsync(Guid connectionId, CancellationToken ct) =>
        await _db
            .DiscordGuildConnections.Where(c => c.Id == connectionId)
            .Select(c => c.GuildId)
            .FirstOrDefaultAsync(ct)
        ?? string.Empty;

    private static DiscordNotificationRoleDto ToDto(DiscordNotificationRole r, int optInCount) =>
        new(
            r.Id,
            r.GuildConnectionId,
            r.DiscordRoleId,
            r.RoleName,
            r.SelfAssignEnabled,
            r.DmEnabled,
            r.ButtonMessageId,
            r.ButtonChannelId,
            optInCount,
            r.CreatedAt,
            r.UpdatedAt
        );
}
