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

using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Domain.MediaShare.Entities;
using NomNomzBot.Domain.MediaShare.Events;

namespace NomNomzBot.Infrastructure.Notifications.Sources;

/// <summary>
/// A media share entry cost the bot still owes (<see cref="MediaRefundFailedEvent"/>): one item per request,
/// gone once the request no longer holds its ledger reference.
/// </summary>
public sealed class MediaRefundFailedSource(IApplicationDbContext db, TimeProvider clock)
    : IActionRequiredSource
{
    private const string KeyPrefix = "media-refund-failed:";

    /// <summary>How long an owed refund stays in the inbox.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromDays(7);

    public string SourceKey => "media_refunds";

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [KeyPrefix];

    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } =
    [nameof(MediaRefundFailedEvent)];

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
                && e.EventType == nameof(MediaRefundFailedEvent)
                && e.OccurredAt >= since
            )
            .OrderBy(e => e.OccurredAt)
            .ToListAsync(cancellationToken);

        // The latest failure per request speaks for it.
        Dictionary<Guid, OwedRefund> owed = [];
        foreach (EventJournal entry in failures.Where(e => !e.PayloadIsEncrypted))
        {
            JObject payload = JObject.Parse(entry.Payload);
            Guid requestId = payload.Value<string>(nameof(MediaRefundFailedEvent.RequestId)) switch
            {
                { } text => Guid.Parse(text),
                null => Guid.Empty,
            };
            owed[requestId] = new(
                payload.Value<long?>(nameof(MediaRefundFailedEvent.Amount)) ?? 0,
                entry.OccurredAt
            );
        }

        if (owed.Count == 0)
            return Result.Success<List<ActionRequiredItemDto>>([]);

        // A request that lost its ledger reference has been paid since.
        List<MediaShareRequest> unpaid = await db
            .MediaShareRequests.AsNoTracking()
            .Where(r =>
                r.BroadcasterId == channelId
                && owed.Keys.Contains(r.Id)
                && r.EntryCostLedgerEntryId != null
            )
            .ToListAsync(cancellationToken);

        List<Guid> requesterIds = [.. unpaid.Select(r => r.RequesterUserId)];
        Dictionary<Guid, string> names = await db
            .Users.AsNoTracking()
            .Where(u => requesterIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);

        List<ActionRequiredItemDto> items =
        [
            .. unpaid
                .Where(r => !dismissedKeys.Contains(KeyPrefix + r.Id))
                .Select(r =>
                    ToItem(
                        r.Id,
                        names.GetValueOrDefault(r.RequesterUserId) ?? r.RequesterTwitchUserId,
                        owed[r.Id]
                    )
                ),
        ];
        return Result.Success(items);
    }

    private static ActionRequiredItemDto ToItem(
        Guid requestId,
        string viewerName,
        OwedRefund refund
    ) =>
        new(
            Id: KeyPrefix + requestId,
            Kind: "media_refund_failed",
            Severity: "warning",
            TitleKey: "attention_media_refund_failed_title",
            MessageKey: "attention_media_refund_failed_message",
            Parameters: new()
            {
                ["viewerName"] = viewerName,
                ["amount"] = refund.Amount.ToString(CultureInfo.InvariantCulture),
            },
            DetectedAt: refund.At,
            DeepLinkRoute: DeepLinkRoutes.Economy,
            SourceUserId: null,
            SourceUserName: null,
            Count: 1,
            QueueItemIds: []
        );

    private sealed record OwedRefund(long Amount, DateTime At);

    public Task<Result<List<string>>> ResolveDismissalKeysAsync(
        Guid channelId,
        string itemId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success<List<string>>([itemId]));
}
