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
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Domain.Moderation.Events;

namespace NomNomzBot.Infrastructure.Notifications.Sources;

/// <summary>
/// A part of the raid defence Twitch refused (<see cref="RaidDefenceActionFailedEvent"/>): restricting the marked
/// accounts, or turning Shield Mode on. Read back from the journal over the last <see cref="Window"/>, one item
/// per part. The key is the newest failure, so a later failure surfaces again after a dismissal.
/// </summary>
public sealed class RaidDefenceFailedSource(IApplicationDbContext db, TimeProvider clock)
    : IActionRequiredSource
{
    private const string KeyPrefix = "raid-defence-failed:";

    /// <summary>How long a failure stays in the inbox, long enough to cover one stream.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);

    public string SourceKey => "raid_defence_failures";

    public bool ConcernsModeration => true;

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [KeyPrefix];

    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } =
    [nameof(RaidDefenceActionFailedEvent)];

    public async Task<Result<List<ActionRequiredItemDto>>> GetItemsAsync(
        Guid channelId,
        IReadOnlySet<string> dismissedKeys,
        CancellationToken cancellationToken = default
    )
    {
        DateTime since = clock.GetUtcNow().UtcDateTime - Window;
        List<EventJournal> failures = await db
            .EventJournals.AsNoTracking()
            .Where(e =>
                e.BroadcasterId == channelId
                && e.EventType == nameof(RaidDefenceActionFailedEvent)
                && !e.PayloadIsEncrypted
                && e.OccurredAt >= since
            )
            .OrderByDescending(e => e.OccurredAt)
            .ToListAsync(cancellationToken);

        List<ActionRequiredItemDto> items =
        [
            .. failures
                .GroupBy(e => IsShield(e.Payload))
                .Select(part => ToItem(part.First(), part.Key, part.Count()))
                .Where(item => !dismissedKeys.Contains(item.Id)),
        ];
        return Result.Success(items);
    }

    public Task<Result<List<string>>> ResolveDismissalKeysAsync(
        Guid channelId,
        string itemId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success<List<string>>([itemId]));

    // The event has two actions, "restrict" and "shield", and only the action can hold a bare "shield" value.
    private static bool IsShield(string payload) =>
        payload.Contains("\"shield\"", StringComparison.Ordinal);

    private static ActionRequiredItemDto ToItem(EventJournal newest, bool shield, int count) =>
        new(
            Id: KeyPrefix + newest.EventId,
            Kind: "raid_defence_failed",
            Severity: "warning",
            TitleKey: "attention_raid_defense_failed_title",
            MessageKey: shield switch
            {
                true => "attention_raid_defense_shield_failed_message",
                false => "attention_raid_defense_restrict_failed_message",
            },
            Parameters: new Dictionary<string, string>(),
            DetectedAt: newest.OccurredAt,
            DeepLinkRoute: DeepLinkRoutes.GrantPermissions,
            SourceUserId: null,
            SourceUserName: null,
            Count: count,
            QueueItemIds: []
        );
}
