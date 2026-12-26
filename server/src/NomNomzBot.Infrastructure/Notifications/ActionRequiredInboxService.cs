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
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Domain.Notifications.Entities;

namespace NomNomzBot.Infrastructure.Notifications;

/// <summary>
/// Aggregates the action-required inbox (S071a, plan item A0) from every registered
/// <see cref="IActionRequiredSource"/>. The inbox owns only what is common to all sources: loading and writing
/// the persisted <see cref="ActionRequiredDismissal"/> rows, routing a dismiss to the source that minted the id,
/// and ordering the result newest first. A dismissal is pushed as a live invalidation so every open dashboard
/// of the channel drops the item at once. A source that fails is logged and reported as ONE
/// <c>source_unavailable</c> item naming what could not be checked and why, so one broken subsystem never
/// blanks the whole inbox and never hides silently. The inbox itself mints and dismisses that item.
/// </summary>
public sealed class ActionRequiredInboxService(
    IEnumerable<IActionRequiredSource> sources,
    IApplicationDbContext db,
    TimeProvider clock,
    IActionRequiredChangeNotifier changeNotifier,
    ILogger<ActionRequiredInboxService> logger
) : IActionRequiredInboxService
{
    private const string SourceUnavailableKeyPrefix = "source-unavailable:";

    private readonly List<IActionRequiredSource> _sources = [.. sources];

    public async Task<Result<List<ActionRequiredItemDto>>> GetItemsAsync(
        Guid channelId,
        CancellationToken cancellationToken = default
    )
    {
        HashSet<string> dismissedKeys = await LoadDismissedKeysAsync(channelId, cancellationToken);
        // A channel that did not onboard shows only what its moderators can act on (Stoney, 2026-11-18).
        bool notOnboarded = await db.Channels.AnyAsync(
            c => c.Id == channelId && !c.IsOnboarded,
            cancellationToken
        );
        List<ActionRequiredItemDto> items = [];
        foreach (
            IActionRequiredSource source in _sources.Where(s =>
                !notOnboarded || s.ConcernsModeration
            )
        )
        {
            Result<List<ActionRequiredItemDto>> produced = await source.GetItemsAsync(
                channelId,
                dismissedKeys,
                cancellationToken
            );
            if (produced.IsFailure)
            {
                logger.LogWarning(
                    "Action-required source {Source} failed for {ChannelId}: {Error}",
                    source.GetType().Name,
                    channelId,
                    produced.ErrorMessage
                );
                // The UTC day is part of the key: a dismissal quiets today's failure only, so a
                // check that is still broken tomorrow surfaces again instead of hiding for good.
                string unavailableKey =
                    $"{SourceUnavailableKeyPrefix}{source.SourceKey}:{clock.GetUtcNow():yyyy-MM-dd}";
                if (!dismissedKeys.Contains(unavailableKey))
                    items.Add(ToSourceUnavailableItem(unavailableKey, source.SourceKey));
                continue;
            }

            items.AddRange(produced.Value);
        }

        return Result.Success(items.OrderByDescending(i => i.DetectedAt).ToList());
    }

    private ActionRequiredItemDto ToSourceUnavailableItem(string id, string sourceKey) =>
        new(
            Id: id,
            Kind: "source_unavailable",
            Severity: "warning",
            TitleKey: "attention_source_unavailable_title",
            MessageKey: "attention_source_unavailable_message",
            Parameters: new() { ["source"] = sourceKey },
            DetectedAt: clock.GetUtcNow().UtcDateTime,
            DeepLinkRoute: DeepLinkRoutes.Integrations,
            SourceUserId: null,
            SourceUserName: null,
            Count: 1,
            QueueItemIds: []
        );

    public async Task<Result<int>> DismissAsync(
        Guid channelId,
        Guid dismissedByUserId,
        List<string> ids,
        CancellationToken cancellationToken = default
    )
    {
        List<string> requestedIds =
        [
            .. ids.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal),
        ];
        if (requestedIds.Count == 0)
            return Result.Failure<int>("No item ids given.", "VALIDATION_FAILED");

        List<string> itemKeys = [];
        List<(IActionRequiredSource Source, string ItemId)> dismissed = [];
        foreach (string id in requestedIds)
        {
            if (id.StartsWith(SourceUnavailableKeyPrefix, StringComparison.Ordinal))
            {
                itemKeys.Add(id);
                continue;
            }

            IActionRequiredSource? owner = _sources.FirstOrDefault(s =>
                s.KeyPrefixes.Any(prefix => id.StartsWith(prefix, StringComparison.Ordinal))
            );
            if (owner is null)
                return Result.Failure<int>(
                    $"Unknown action-required item id '{id}'.",
                    "VALIDATION_FAILED"
                );

            Result<List<string>> keys = await owner.ResolveDismissalKeysAsync(
                channelId,
                id,
                cancellationToken
            );
            if (keys.IsFailure)
                return keys.ToTyped<int>();
            itemKeys.AddRange(keys.Value);
            dismissed.Add((owner, id));
        }

        Result<int> persisted = await PersistDismissalsAsync(
            channelId,
            dismissedByUserId,
            [.. itemKeys.Distinct(StringComparer.Ordinal)],
            cancellationToken
        );
        foreach ((IActionRequiredSource source, string itemId) in dismissed)
            await source.OnDismissedAsync(channelId, itemId, dismissedByUserId, cancellationToken);

        return persisted;
    }

    private async Task<Result<int>> PersistDismissalsAsync(
        Guid channelId,
        Guid dismissedByUserId,
        List<string> newKeys,
        CancellationToken cancellationToken
    )
    {
        // Cross-tenant-safe uniqueness check: bypass the ambient tenant filter and re-apply the
        // soft-delete predicate explicitly, matching the filtered unique index (ChannelId, ItemKey).
        List<string> alreadyDismissed = await db
            .ActionRequiredDismissals.IgnoreQueryFilters()
            .Where(d => d.ChannelId == channelId && d.DeletedAt == null)
            .Where(d => newKeys.Contains(d.ItemKey))
            .Select(d => d.ItemKey)
            .ToListAsync(cancellationToken);
        HashSet<string> existingKeys = new(alreadyDismissed, StringComparer.Ordinal);

        DateTime dismissedAt = clock.GetUtcNow().UtcDateTime;
        List<ActionRequiredDismissal> rows =
        [
            .. newKeys
                .Where(key => !existingKeys.Contains(key))
                .Select(key => new ActionRequiredDismissal
                {
                    ChannelId = channelId,
                    ItemKey = key,
                    DismissedByUserId = dismissedByUserId,
                    DismissedAt = dismissedAt,
                }),
        ];
        if (rows.Count == 0)
            return Result.Success(0);

        db.ActionRequiredDismissals.AddRange(rows);
        await db.SaveChangesAsync(cancellationToken);
        // Every other dashboard open on this channel drops the dismissed items too.
        changeNotifier.NotifyChanged(channelId);
        return Result.Success(rows.Count);
    }

    private async Task<HashSet<string>> LoadDismissedKeysAsync(
        Guid channelId,
        CancellationToken cancellationToken
    )
    {
        List<string> keys = await db
            .ActionRequiredDismissals.IgnoreQueryFilters()
            .Where(d => d.ChannelId == channelId && d.DeletedAt == null)
            .Select(d => d.ItemKey)
            .ToListAsync(cancellationToken);
        return new HashSet<string>(keys, StringComparer.Ordinal);
    }
}
