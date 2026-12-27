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
using NomNomzBot.Infrastructure.Music;

namespace NomNomzBot.Infrastructure.Notifications.Sources;

/// <summary>
/// YouTube moderation the daily limit refused (<see cref="YouTubeModerationPausedEvent"/>): the viewer or the
/// message is still in chat. All refusals since the last midnight Pacific time, when the limit resets, are ONE
/// item per channel that counts them.
/// </summary>
public sealed class YouTubeModerationPausedSource(IApplicationDbContext db, TimeProvider clock)
    : IActionRequiredSource
{
    private const string KeyPrefix = "youtube-moderation-paused:";

    public string SourceKey => "youtube_moderation_paused";

    public bool ConcernsModeration => true;

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [KeyPrefix];

    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } =
    [nameof(YouTubeModerationPausedEvent)];

    public async Task<Result<List<ActionRequiredItemDto>>> GetItemsAsync(
        Guid channelId,
        IReadOnlySet<string> dismissedKeys,
        CancellationToken cancellationToken = default
    )
    {
        DateTime since = YouTubeQuotaCooldown
            .NextPacificMidnight(clock.GetUtcNow())
            .AddDays(-1)
            .UtcDateTime;
        List<EventJournal> refusals = await db
            .EventJournals.AsNoTracking()
            .Where(e =>
                e.BroadcasterId == channelId
                && e.EventType == nameof(YouTubeModerationPausedEvent)
                && e.OccurredAt >= since
            )
            .OrderBy(e => e.OccurredAt)
            .ToListAsync(cancellationToken);
        if (refusals.Count == 0)
            return Result.Success<List<ActionRequiredItemDto>>([]);

        string key = $"{KeyPrefix}{channelId}:{refusals[0].OccurredAt.Ticks}";
        if (dismissedKeys.Contains(key))
            return Result.Success<List<ActionRequiredItemDto>>([]);

        ActionRequiredItemDto item = new(
            Id: key,
            Kind: "youtube_moderation_paused",
            Severity: "warning",
            TitleKey: "attention_youtube_moderation_paused_title",
            MessageKey: "attention_youtube_moderation_paused_message",
            Parameters: new(),
            DetectedAt: refusals[^1].OccurredAt,
            DeepLinkRoute: DeepLinkRoutes.Integrations,
            SourceUserId: null,
            SourceUserName: null,
            Count: refusals.Count,
            QueueItemIds: []
        );
        return Result.Success<List<ActionRequiredItemDto>>([item]);
    }

    public Task<Result<List<string>>> ResolveDismissalKeysAsync(
        Guid channelId,
        string itemId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success<List<string>>([itemId]));
}
