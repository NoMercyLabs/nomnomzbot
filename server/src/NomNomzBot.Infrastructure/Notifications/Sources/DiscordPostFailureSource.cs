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
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Domain.Discord.Entities;
using NomNomzBot.Domain.Discord.Events;
using NomNomzBot.Infrastructure.Discord;

namespace NomNomzBot.Infrastructure.Notifications.Sources;

/// <summary>
/// Discord notification settings whose last channel post failed (the bot lost access, the channel is gone).
/// One item per setting; a later good post of the same setting clears it. The key carries the failure time,
/// so a new failure after a dismissal comes back. A failed personal DM (closed DMs) is the viewer's choice,
/// not the owner's to fix, so DM rows never count.
/// </summary>
public sealed class DiscordPostFailureSource(IApplicationDbContext db) : IActionRequiredSource
{
    private const string KeyPrefix = "discord-post-failed:";

    public string SourceKey => "discord_posts";

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [KeyPrefix];

    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } =
    [nameof(DiscordNotificationDispatchedEvent)];

    public async Task<Result<List<ActionRequiredItemDto>>> GetItemsAsync(
        Guid channelId,
        IReadOnlySet<string> dismissedKeys,
        CancellationToken cancellationToken = default
    )
    {
        IQueryable<DiscordNotificationDispatch> channelPosts = db
            .DiscordNotificationDispatches.IgnoreQueryFilters()
            .Where(d =>
                d.BroadcasterId == channelId
                && !d.DedupeKey.Contains(DiscordNotificationDispatcher.DmKeyMarker)
            );

        List<DiscordNotificationDispatch> failures = await channelPosts
            .Where(d => d.Status == DiscordNotificationDispatcher.StatusFailed)
            .ToListAsync(cancellationToken);
        Dictionary<Guid, DateTime> lastSent = await channelPosts
            .Where(d => d.Status == DiscordNotificationDispatcher.StatusSent)
            .GroupBy(d => d.NotificationConfigId)
            .ToDictionaryAsync(
                group => group.Key,
                group => group.Max(d => d.DispatchedAt),
                cancellationToken
            );

        List<ActionRequiredItemDto> items =
        [
            .. failures
                .GroupBy(d => d.NotificationConfigId)
                .Select(group => group.OrderByDescending(d => d.DispatchedAt).First())
                .Where(failure =>
                    !lastSent.TryGetValue(failure.NotificationConfigId, out DateTime sentAt)
                    || sentAt < failure.DispatchedAt
                )
                .Select(ToItem)
                .Where(item => !dismissedKeys.Contains(item.Id)),
        ];
        return Result.Success(items);
    }

    public Task<Result<List<string>>> ResolveDismissalKeysAsync(
        Guid channelId,
        string itemId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success<List<string>>([itemId]));

    private static ActionRequiredItemDto ToItem(DiscordNotificationDispatch failure) =>
        new(
            Id: $"{KeyPrefix}{failure.NotificationConfigId}:{failure.DispatchedAt.Ticks}",
            Kind: "discord_post_failed",
            Severity: "warning",
            TitleKey: "attention_discord_post_failed_title",
            MessageKey: "attention_discord_post_failed_message",
            Parameters: new Dictionary<string, string>
            {
                ["trigger"] = failure.TriggerType,
                ["error"] = failure.Error ?? "",
            },
            DetectedAt: failure.DispatchedAt,
            DeepLinkRoute: "discord",
            SourceUserId: null,
            SourceUserName: null,
            Count: 1,
            QueueItemIds: []
        );
}
