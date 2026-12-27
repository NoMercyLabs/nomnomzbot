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
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Domain.Rewards.Events;

namespace NomNomzBot.Infrastructure.Notifications.Sources;

/// <summary>
/// A channel point redemption the bot could not run (<see cref="RedemptionNotRunEvent"/>): the reward has nothing
/// to run, or its run failed. One item per redemption, so the streamer sees which reward needs fixing.
/// </summary>
public sealed class RedemptionNotRunSource(IApplicationDbContext db, TimeProvider clock)
    : IActionRequiredSource
{
    private const string KeyPrefix = "redemption-not-run:";

    /// <summary>How long a redemption that did not run stays in the inbox — long enough to cover one stream.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);

    public string SourceKey => "reward_redemptions";

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [KeyPrefix];

    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } =
    [nameof(RedemptionNotRunEvent)];

    public async Task<Result<List<ActionRequiredItemDto>>> GetItemsAsync(
        Guid channelId,
        IReadOnlySet<string> dismissedKeys,
        CancellationToken cancellationToken = default
    )
    {
        DateTime since = clock.GetUtcNow().UtcDateTime - Window;
        List<EventJournal> notRun = await db
            .EventJournals.AsNoTracking()
            .Where(e =>
                e.BroadcasterId == channelId
                && e.EventType == nameof(RedemptionNotRunEvent)
                && e.OccurredAt >= since
            )
            .OrderBy(e => e.OccurredAt)
            .ToListAsync(cancellationToken);

        List<ActionRequiredItemDto> items =
        [
            .. notRun
                .Select(entry => (Key: KeyPrefix + entry.EventId, Entry: entry))
                .Where(pair => !dismissedKeys.Contains(pair.Key))
                .Select(pair => ToItem(pair.Key, pair.Entry)),
        ];
        return Result.Success(items);
    }

    public Task<Result<List<string>>> ResolveDismissalKeysAsync(
        Guid channelId,
        string itemId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success<List<string>>([itemId]));

    private static ActionRequiredItemDto ToItem(string key, EventJournal entry)
    {
        JObject? payload = entry.PayloadIsEncrypted ? null : ParsePayload(entry.Payload);
        string reason =
            payload?.Value<string>(nameof(RedemptionNotRunEvent.Reason))
            ?? RedemptionNotRunEvent.RunFailed;
        bool refunded = payload?.Value<bool?>(nameof(RedemptionNotRunEvent.Refunded)) ?? false;
        Dictionary<string, string> parameters = new()
        {
            ["rewardTitle"] =
                payload?.Value<string>(nameof(RedemptionNotRunEvent.RewardTitle)) ?? string.Empty,
            ["viewerName"] =
                payload?.Value<string>(nameof(RedemptionNotRunEvent.ViewerDisplayName))
                ?? string.Empty,
        };

        return new ActionRequiredItemDto(
            Id: key,
            Kind: "redemption_not_run",
            Severity: "warning",
            TitleKey: "attention_redemption_not_run_title",
            MessageKey: MessageKeyOf(reason, refunded),
            Parameters: parameters,
            DetectedAt: entry.OccurredAt,
            DeepLinkRoute: DeepLinkRoutes.ChannelPoints,
            SourceUserId: null,
            SourceUserName: null,
            Count: 1,
            QueueItemIds: []
        );
    }

    private static string MessageKeyOf(string reason, bool refunded) =>
        (reason, refunded) switch
        {
            (_, false) => "attention_redemption_not_refunded_message",
            (RedemptionNotRunEvent.NothingToRun, true) =>
                "attention_redemption_nothing_to_run_message",
            (RedemptionNotRunEvent.SpeechAllowanceSpent, true) =>
                "attention_redemption_speech_allowance_message",
            (RedemptionNotRunEvent.SpeechRefused, true) =>
                "attention_redemption_speech_refused_message",
            _ => "attention_redemption_run_failed_message",
        };

    private static JObject? ParsePayload(string payload)
    {
        try
        {
            return JObject.Parse(payload);
        }
        catch (JsonReaderException)
        {
            return null;
        }
    }
}
