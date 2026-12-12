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
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Domain.Discord.Entities;

namespace NomNomzBot.Infrastructure.Discord;

/// <inheritdoc cref="IDiscordPresenceService" />
/// <remarks>
/// Per linked guild with "Post live members" on: a Twitch-linked member who turns purple gets the guild's
/// live role and one go-live post made with the guild owner's own go-live rule, template and live channel.
/// One post per member per stream, and at most one per member per 10 minutes. When the member stops
/// streaming the role is taken back. Discord permission failures surface as a failed dispatch row and a log
/// line, never as a post.
/// </remarks>
public sealed class DiscordPresenceService : IDiscordPresenceService
{
    internal static readonly TimeSpan MemberPostInterval = TimeSpan.FromMinutes(10);

    private const string GoLiveTrigger = "go_live";

    private readonly IApplicationDbContext _db;
    private readonly IDiscordNotificationDispatcher _dispatcher;
    private readonly IDiscordBotGateway _gateway;
    private readonly IOutboundSanctionAccessor _sanctions;
    private readonly TimeProvider _time;
    private readonly ILogger<DiscordPresenceService> _logger;

    public DiscordPresenceService(
        IApplicationDbContext db,
        IDiscordNotificationDispatcher dispatcher,
        IDiscordBotGateway gateway,
        IOutboundSanctionAccessor sanctions,
        TimeProvider time,
        ILogger<DiscordPresenceService> logger
    )
    {
        _db = db;
        _dispatcher = dispatcher;
        _gateway = gateway;
        _sanctions = sanctions;
        _time = time;
        _logger = logger;
    }

    public async Task HandleAsync(DiscordPresenceUpdate update, CancellationToken ct = default)
    {
        List<DiscordGuildConnection> connections = await _db
            .DiscordGuildConnections.Where(c =>
                c.GuildId == update.GuildId
                && c.PostLiveMembers
                && c.BotInstalled
                && c.StreamerEnabled
                && c.ServerConsentStatus == "approved"
            )
            .ToListAsync(ct);

        foreach (DiscordGuildConnection connection in connections)
        {
            if (update.IsStreamingOnTwitch)
                await HandleStreamingAsync(connection, update, ct);
            else
                await HandleStoppedAsync(connection, update.UserId, ct);
        }
    }

    private async Task HandleStreamingAsync(
        DiscordGuildConnection connection,
        DiscordPresenceUpdate update,
        CancellationToken ct
    )
    {
        DateTime now = _time.GetUtcNow().UtcDateTime;
        bool openRow = await _db.DiscordPresencePosts.AnyAsync(
            p =>
                p.GuildConnectionId == connection.Id
                && p.DiscordUserId == update.UserId
                && p.EndedAt == null,
            ct
        );
        // Without a start time an open row means the same stream is still running.
        if (update.StartedAt is null && openRow)
            return;

        long startMs = (
            update.StartedAt ?? new DateTimeOffset(now, TimeSpan.Zero)
        ).ToUnixTimeMilliseconds();
        string streamKey = $"{update.StreamUrl}|{startMs}";

        bool alreadyHandled = await _db.DiscordPresencePosts.AnyAsync(
            p =>
                p.GuildConnectionId == connection.Id
                && p.DiscordUserId == update.UserId
                && p.StreamKey == streamKey,
            ct
        );
        if (alreadyHandled)
            return;

        DateTime windowStart = now - MemberPostInterval;
        bool postedRecently = await _db.DiscordPresencePosts.AnyAsync(
            p =>
                p.GuildConnectionId == connection.Id
                && p.DiscordUserId == update.UserId
                && p.PostedAt > windowStart,
            ct
        );
        if (postedRecently)
            return;

        using IDisposable sanction = _sanctions.Begin(
            OutboundSanction.ChannelConfiguration("discord_live_members_notification")
        );

        string status = await PostAsync(connection, update, streamKey, ct);
        bool roleApplied = await ApplyRoleAsync(connection, update.UserId, ct);

        _db.DiscordPresencePosts.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = connection.BroadcasterId,
                GuildConnectionId = connection.Id,
                DiscordUserId = update.UserId,
                TwitchLogin = update.TwitchLogin!,
                StreamKey = streamKey,
                Status = status,
                RoleApplied = roleApplied,
                PostedAt = now,
            }
        );
        await _db.SaveChangesAsync(ct);
    }

    private async Task<string> PostAsync(
        DiscordGuildConnection connection,
        DiscordPresenceUpdate update,
        string streamKey,
        CancellationToken ct
    )
    {
        Dictionary<string, string> templateData = new(StringComparer.OrdinalIgnoreCase)
        {
            ["broadcaster"] = update.Username ?? update.TwitchLogin!,
            ["channel.name"] = update.Username ?? update.TwitchLogin!,
            ["channel.title"] = update.StreamTitle ?? string.Empty,
            ["channel.game"] = update.GameName ?? string.Empty,
            ["title"] = update.StreamTitle ?? string.Empty,
            ["game"] = update.GameName ?? string.Empty,
            ["provider"] = "twitch",
            ["channel.url"] = update.StreamUrl!,
        };

        Result<DiscordDispatchOutcomeDto> result = await _dispatcher.DispatchAsync(
            new(
                connection.BroadcasterId,
                GoLiveTrigger,
                $"presence:{update.UserId}:{streamKey}",
                StreamId: null,
                templateData,
                LiveSince: update.StartedAt,
                GuildConnectionId: connection.Id
            ),
            ct
        );

        if (result.IsFailure)
        {
            _logger.LogWarning(
                "Discord live-member post skipped for guild {GuildId}: {Error}",
                connection.GuildId,
                result.ErrorMessage
            );
            return "skipped";
        }

        return result.Value.Status;
    }

    private async Task<bool> ApplyRoleAsync(
        DiscordGuildConnection connection,
        string userId,
        CancellationToken ct
    )
    {
        string? roleId = await LiveRoleIdAsync(connection, ct);
        if (roleId is null)
            return false;

        Result added = await _gateway.AddMemberRoleAsync(
            connection.BroadcasterId,
            connection.GuildId,
            userId,
            roleId,
            ct
        );
        if (added.IsFailure)
            _logger.LogWarning(
                "Discord live-member role add failed in guild {GuildId}: {ErrorCode}",
                connection.GuildId,
                added.ErrorCode
            );

        return added.IsSuccess;
    }

    private async Task HandleStoppedAsync(
        DiscordGuildConnection connection,
        string userId,
        CancellationToken ct
    )
    {
        List<DiscordPresencePost> open = await _db
            .DiscordPresencePosts.Where(p =>
                p.GuildConnectionId == connection.Id
                && p.DiscordUserId == userId
                && p.EndedAt == null
            )
            .ToListAsync(ct);
        if (open.Count == 0)
            return;

        string? roleId = await LiveRoleIdAsync(connection, ct);
        DateTime now = _time.GetUtcNow().UtcDateTime;
        foreach (DiscordPresencePost post in open)
        {
            if (post.RoleApplied && roleId is not null)
            {
                Result removed = await _gateway.RemoveMemberRoleAsync(
                    connection.BroadcasterId,
                    connection.GuildId,
                    userId,
                    roleId,
                    ct
                );
                // Keep the row open when Discord refused, so the next presence update retries the removal.
                if (removed.IsFailure && removed.ErrorCode != "DISCORD_NOT_FOUND")
                    continue;
            }

            post.EndedAt = now;
        }

        await _db.SaveChangesAsync(ct);
    }

    private async Task<string?> LiveRoleIdAsync(
        DiscordGuildConnection connection,
        CancellationToken ct
    ) =>
        await _db
            .DiscordLiveRoleConfigs.Where(c => c.GuildConnectionId == connection.Id && c.Enabled)
            .Select(c => c.RoleId)
            .FirstOrDefaultAsync(ct);
}
