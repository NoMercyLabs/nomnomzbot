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
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.EventStore.Entities;

namespace NomNomzBot.Infrastructure.Notifications.Sources;

/// <summary>
/// The bot tried to talk on YouTube while the channel had no live chat (<see cref="YouTubeChatSendOfflineEvent"/>),
/// so the line was dropped. All drops since the last <see cref="YouTubeChatSendResumedEvent"/> are ONE info item,
/// keyed by the first of them; going live on YouTube ends it, and a drop after that starts a new item.
/// </summary>
public sealed class YouTubeChatOfflineSource(IApplicationDbContext db, TimeProvider clock)
    : IActionRequiredSource
{
    private const string KeyPrefix = "youtube-chat-offline:";

    /// <summary>How long a drop stays in the inbox when no go-live ends it first.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);

    public string SourceKey => "youtube_chat_offline";

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [KeyPrefix];

    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } =
    [nameof(YouTubeChatSendOfflineEvent), nameof(YouTubeChatSendResumedEvent)];

    public async Task<Result<List<ActionRequiredItemDto>>> GetItemsAsync(
        Guid channelId,
        IReadOnlySet<string> dismissedKeys,
        CancellationToken cancellationToken = default
    )
    {
        DateTime since = clock.GetUtcNow().UtcDateTime - Window;
        List<EventJournal> events = await db
            .EventJournals.AsNoTracking()
            .Where(e =>
                e.BroadcasterId == channelId
                && e.OccurredAt >= since
                && (
                    e.EventType == nameof(YouTubeChatSendOfflineEvent)
                    || e.EventType == nameof(YouTubeChatSendResumedEvent)
                )
            )
            .OrderBy(e => e.OccurredAt)
            .ToListAsync(cancellationToken);

        DateTime? resumedAt = events
            .LastOrDefault(e => e.EventType == nameof(YouTubeChatSendResumedEvent))
            ?.OccurredAt;
        List<EventJournal> drops =
        [
            .. events.Where(e =>
                e.EventType == nameof(YouTubeChatSendOfflineEvent)
                && (resumedAt is null || e.OccurredAt > resumedAt)
            ),
        ];
        if (drops.Count == 0)
            return Result.Success<List<ActionRequiredItemDto>>([]);

        string key = $"{KeyPrefix}{channelId}:{drops[0].OccurredAt.Ticks}";
        if (dismissedKeys.Contains(key))
            return Result.Success<List<ActionRequiredItemDto>>([]);

        return Result.Success<List<ActionRequiredItemDto>>([ToItem(key, drops[^1].OccurredAt)]);
    }

    public Task<Result<List<string>>> ResolveDismissalKeysAsync(
        Guid channelId,
        string itemId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success<List<string>>([itemId]));

    private static ActionRequiredItemDto ToItem(string key, DateTime detectedAt) =>
        new(
            Id: key,
            Kind: "youtube_chat_offline",
            Severity: "info",
            TitleKey: "attention_youtube_chat_offline_title",
            MessageKey: "attention_youtube_chat_offline_message",
            Parameters: new(),
            DetectedAt: detectedAt,
            DeepLinkRoute: DeepLinkRoutes.Integrations,
            SourceUserId: null,
            SourceUserName: null,
            Count: 1,
            QueueItemIds: []
        );
}
