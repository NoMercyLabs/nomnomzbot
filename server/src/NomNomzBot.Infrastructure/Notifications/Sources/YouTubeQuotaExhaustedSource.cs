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
/// The bot used up the daily YouTube API quota for this channel (<see cref="YouTubeQuotaExhaustedEvent"/>), so
/// YouTube chat, commands and events pause until Google resets it. The events are read back from the journal
/// over the last <see cref="Window"/>. All outages since the last <see cref="YouTubeQuotaRestoredEvent"/> are
/// ONE item per channel, keyed by the first of them; the restore ends it, and an outage after that starts a
/// new item.
/// </summary>
public sealed class YouTubeQuotaExhaustedSource(IApplicationDbContext db, TimeProvider clock)
    : IActionRequiredSource
{
    private const string KeyPrefix = "youtube-quota:";

    /// <summary>How long an outage stays in the inbox when nothing ends it first.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);

    public string SourceKey => "youtube_quota_exhausted";

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [KeyPrefix];

    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } =
    [nameof(YouTubeQuotaExhaustedEvent), nameof(YouTubeQuotaRestoredEvent)];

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
                    e.EventType == nameof(YouTubeQuotaExhaustedEvent)
                    || e.EventType == nameof(YouTubeQuotaRestoredEvent)
                )
            )
            .OrderBy(e => e.OccurredAt)
            .ToListAsync(cancellationToken);

        DateTime? restoredAt = events
            .LastOrDefault(e => e.EventType == nameof(YouTubeQuotaRestoredEvent))
            ?.OccurredAt;
        List<EventJournal> outages =
        [
            .. events.Where(e =>
                e.EventType == nameof(YouTubeQuotaExhaustedEvent)
                && (restoredAt is null || e.OccurredAt > restoredAt)
            ),
        ];
        if (outages.Count == 0)
            return Result.Success<List<ActionRequiredItemDto>>([]);

        string key = $"{KeyPrefix}{channelId}:{outages[0].OccurredAt.Ticks}";
        if (dismissedKeys.Contains(key))
            return Result.Success<List<ActionRequiredItemDto>>([]);

        return Result.Success<List<ActionRequiredItemDto>>([ToItem(key, outages[^1].OccurredAt)]);
    }

    public Task<Result<List<string>>> ResolveDismissalKeysAsync(
        Guid channelId,
        string itemId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success<List<string>>([itemId]));

    private static ActionRequiredItemDto ToItem(string key, DateTime detectedAt) =>
        new(
            Id: key,
            Kind: "youtube_quota_exhausted",
            Severity: "warning",
            TitleKey: "attention_youtube_quota_exhausted_title",
            MessageKey: "attention_youtube_quota_exhausted_message",
            Parameters: new(),
            DetectedAt: detectedAt,
            DeepLinkRoute: DeepLinkRoutes.Integrations,
            SourceUserId: null,
            SourceUserName: null,
            Count: 1,
            QueueItemIds: []
        );
}
