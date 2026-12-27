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
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Domain.Moderation.Events;

namespace NomNomzBot.Infrastructure.Notifications.Sources;

/// <summary>
/// People the spam defense punished by mistake and could not free, because the platform refused
/// (<see cref="SpamRestoreRefusedEvent"/>). One item per refused restore, naming the people and the reason.
/// It stays for the <see cref="Window"/>, because nobody else will notice an innocent viewer who is still banned.
/// </summary>
public sealed class SpamRestoreRefusedSource(IApplicationDbContext db, TimeProvider clock)
    : IActionRequiredSource
{
    private const string KeyPrefix = "spam-restore-refused:";

    /// <summary>Longer than one stream: the ban outlives it, and the streamer may not look every day.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromDays(14);

    public string SourceKey => "spam_restore_refused";

    public bool ConcernsModeration => true;

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [KeyPrefix];

    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } =
    [nameof(SpamRestoreRefusedEvent)];

    public async Task<Result<List<ActionRequiredItemDto>>> GetItemsAsync(
        Guid channelId,
        IReadOnlySet<string> dismissedKeys,
        CancellationToken cancellationToken = default
    )
    {
        DateTime since = clock.GetUtcNow().UtcDateTime - Window;
        List<EventJournal> refusals = await db
            .EventJournals.AsNoTracking()
            .Where(e =>
                e.BroadcasterId == channelId
                && e.EventType == nameof(SpamRestoreRefusedEvent)
                && e.OccurredAt >= since
            )
            .OrderByDescending(e => e.OccurredAt)
            .ToListAsync(cancellationToken);

        List<ActionRequiredItemDto> items = [];
        foreach (EventJournal refusal in refusals)
        {
            string key = KeyPrefix + refusal.EventId;
            if (dismissedKeys.Contains(key))
                continue;

            JObject? payload = refusal.PayloadIsEncrypted ? null : ParsePayload(refusal.Payload);
            List<string> accounts =
                payload?[nameof(SpamRestoreRefusedEvent.AccountIds)]?.ToObject<List<string>>()
                ?? [];
            if (accounts.Count == 0)
                continue;

            string names = await NamesAsync(channelId, accounts, cancellationToken);
            string reason =
                payload?.Value<string>(nameof(SpamRestoreRefusedEvent.Reason)) ?? string.Empty;
            items.Add(ToItem(key, refusal.OccurredAt, accounts.Count, names, reason));
        }

        return Result.Success(items);
    }

    public Task<Result<List<string>>> ResolveDismissalKeysAsync(
        Guid channelId,
        string itemId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success<List<string>>([itemId]));

    // The catch that punished the account holds its name; an account with no such row shows its id.
    private async Task<string> NamesAsync(
        Guid channelId,
        List<string> accounts,
        CancellationToken ct
    )
    {
        var rows = await db
            .SpamDetections.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(d =>
                d.BroadcasterId == channelId
                && d.DeletedAt == null
                && accounts.Contains(d.SubjectPlatformUserId)
            )
            .Select(d => new { d.SubjectPlatformUserId, d.SubjectDisplayName })
            .Distinct()
            .ToListAsync(ct);

        return string.Join(
            ", ",
            accounts.Select(id =>
                rows.Find(r => r.SubjectPlatformUserId == id)?.SubjectDisplayName ?? id
            )
        );
    }

    private static ActionRequiredItemDto ToItem(
        string key,
        DateTime at,
        int count,
        string names,
        string reason
    ) =>
        new(
            Id: key,
            Kind: "spam_restore_refused",
            Severity: "warning",
            TitleKey: "attention_spam_restore_refused_title",
            MessageKey: (reason.Length == 0) switch
            {
                true => "attention_spam_restore_refused_no_reason_message",
                false => "attention_spam_restore_refused_message",
            },
            Parameters: new Dictionary<string, string>
            {
                ["count"] = count.ToString(CultureInfo.InvariantCulture),
                ["names"] = names,
                ["reason"] = reason,
            },
            DetectedAt: at,
            DeepLinkRoute: DeepLinkRoutes.Banned,
            SourceUserId: null,
            SourceUserName: null,
            Count: count,
            QueueItemIds: []
        );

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
