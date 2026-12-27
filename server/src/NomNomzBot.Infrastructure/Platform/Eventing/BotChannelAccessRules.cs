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
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Platform.Eventing;

/// <summary>
/// The one rule for "did this channel ban or disconnect the bot?". A disconnect is the streamer's dead Twitch
/// sign-in. A ban is what Twitch revoked the bot's chat topics for; it stays on those registry rows until the
/// ban is over, so it needs no storage of its own. It counts only where the streamer picked the shared bot. The
/// two never imply each other.
/// </summary>
public static class BotChannelAccessRules
{
    /// <summary>Twitch's revocation reason for a banned bot; it says nothing about the streamer's sign-in.</summary>
    public const string BannedReason = "chat_user_banned";

    /// <summary>Twitch's revocation reason for a streamer who disconnected the app.</summary>
    public const string DisconnectedReason = "authorization_revoked";

    private const string PlatformBotProvider = "twitch_bot";

    public static async Task<BotChannelAccess> ReadAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        bool disconnected = await IsDisconnectedAsync(db, broadcasterId, cancellationToken);
        BotChannelBan? ban = await FindBanAsync(db, broadcasterId, cancellationToken);
        bool hasLeft = await ChannelOpenness.HasLeftAsync(db, broadcasterId, cancellationToken);
        return new BotChannelAccess(disconnected, ban, hasLeft);
    }

    /// <summary>True when the streamer signed in once and that sign-in no longer works.</summary>
    public static async Task<bool> IsDisconnectedAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        string? status = await db
            .IntegrationConnections.IgnoreQueryFilters()
            .Where(c =>
                c.Provider == AuthEnums.IntegrationProvider.Twitch
                && c.BroadcasterId == broadcasterId
                && c.DeletedAt == null
            )
            .Select(c => c.Status)
            .FirstOrDefaultAsync(cancellationToken);
        return status is not null && AuthEnums.IntegrationStatus.RequiresReconnect(status);
    }

    /// <summary>Every channel <see cref="IsDisconnectedAsync"/> is true for, in one read.</summary>
    public static async Task<HashSet<Guid>> DisconnectedChannelsAsync(
        IApplicationDbContext db,
        CancellationToken cancellationToken
    )
    {
        // A channel has at most one live Twitch connection (a unique index holds that).
        Dictionary<Guid, string> statuses = await db
            .IntegrationConnections.IgnoreQueryFilters()
            .Where(c =>
                c.Provider == AuthEnums.IntegrationProvider.Twitch
                && c.BroadcasterId != null
                && c.DeletedAt == null
            )
            .Select(c => new { BroadcasterId = c.BroadcasterId!.Value, c.Status })
            .ToDictionaryAsync(c => c.BroadcasterId, c => c.Status, cancellationToken);
        return
        [
            .. statuses
                .Where(c => AuthEnums.IntegrationStatus.RequiresReconnect(c.Value))
                .Select(c => c.Key),
        ];
    }

    /// <summary>The channel's chat topics that carry a ban, retired ones included.</summary>
    public static IQueryable<EventSubSubscription> BanRows(
        IApplicationDbContext db,
        Guid broadcasterId
    ) =>
        db
            .EventSubSubscriptions.IgnoreQueryFilters()
            .Where(s => s.BroadcasterId == broadcasterId && s.LastError == BannedReason);

    /// <summary>
    /// True when the ban names the bot that reads chat now. A replaced bot's ban says nothing about its successor.
    /// </summary>
    public static bool IsBanOf(EventSubSubscription row, string? platformBotTwitchUserId) =>
        platformBotTwitchUserId is null
        || !row.Condition.TryGetValue("user_id", out string? banned)
        || string.Equals(banned, platformBotTwitchUserId, StringComparison.Ordinal);

    /// <summary>Ends a ban: every chat topic is wanted again and starts from a clean state.</summary>
    public static void LiftBan(IEnumerable<EventSubSubscription> banRows)
    {
        foreach (EventSubSubscription row in banRows)
        {
            row.LastError = null;
            if (row.DeletedAt is not null || row.Status == "enabled")
                continue;
            row.Status = "pending";
            row.Enabled = true;
        }
    }

    /// <summary>The Twitch id of the bot account that reads chat in every channel, or null when there is none.</summary>
    public static Task<string?> PlatformBotTwitchUserIdAsync(
        IApplicationDbContext db,
        CancellationToken cancellationToken
    ) =>
        db
            .IntegrationConnections.IgnoreQueryFilters()
            .Where(c =>
                c.Provider == PlatformBotProvider && c.BroadcasterId == null && c.DeletedAt == null
            )
            .Select(c => c.ProviderAccountId)
            .FirstOrDefaultAsync(cancellationToken);

    private static async Task<BotChannelBan?> FindBanAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        List<EventSubSubscription> rows = await BanRows(db, broadcasterId)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        // Where another account reads and speaks, a ban of the shared bot changes nothing.
        if (
            rows.Count == 0
            || !await ChannelVoices.IsSharedBotAsync(db, broadcasterId, cancellationToken)
        )
            return null;

        string? platformBotId = await PlatformBotTwitchUserIdAsync(db, cancellationToken);
        List<EventSubSubscription> current =
        [
            .. rows.Where(r => r.DeletedAt is null && IsBanOf(r, platformBotId)),
        ];
        if (current.Count == 0)
            return null;

        string bannedId =
            current
                .Select(r => r.Condition.GetValueOrDefault("user_id"))
                .FirstOrDefault(id => id is not null)
            ?? platformBotId
            ?? string.Empty;
        string? username = await db
            .BotAccounts.IgnoreQueryFilters()
            .Where(b =>
                b.BotUserId == bannedId
                && b.Platform == AuthEnums.Platform.Twitch
                && b.DeletedAt == null
            )
            .Select(b => b.BotUsername)
            .FirstOrDefaultAsync(cancellationToken);
        return new BotChannelBan(bannedId, username ?? bannedId, current.Min(r => r.UpdatedAt));
    }
}
