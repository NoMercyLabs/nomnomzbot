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
using NomNomzBot.Domain.Billing.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Billing;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Notifications.Sources;

/// <summary>
/// Tells the operator that a deleted channel, or its files, could not be removed, or that its paid plan did not
/// stop. It ends by itself when a later run succeeds. A new failure shows again after the old one was dismissed.
/// </summary>
internal sealed class ChannelPurgeFailedSource(
    IApplicationDbContext db,
    ChannelFiles files,
    TimeProvider clock
) : IActionRequiredSource
{
    private const string KeyPrefix = "channel-purge-failed:";
    private const string PaidPlanKeyPrefix = "channel-purge-paid-plan:";

    public string SourceKey => "channel_purge";

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [KeyPrefix, PaidPlanKeyPrefix];

    // The purge writes no journaled event.
    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } = [];

    public async Task<Result<List<ActionRequiredItemDto>>> GetItemsAsync(
        Guid channelId,
        IReadOnlySet<string> dismissedKeys,
        CancellationToken cancellationToken = default
    )
    {
        if (!await db.IsOperatorChannelAsync(channelId, cancellationToken))
            return Result.Success<List<ActionRequiredItemDto>>([]);

        List<ComplianceAuditLog> stuck = await LastTryOfStuckChannelsAsync(cancellationToken);
        List<ComplianceAuditLog> purged = await db.CompletedPurges().ToListAsync(cancellationToken);
        List<ComplianceAuditLog> failed =
        [
            .. stuck.Where(row => row.Outcome == ChannelPurgeAudit.Failed),
            .. purged.Where(row => files.Exist(row.BroadcasterId!.Value)),
        ];
        List<ActionRequiredItemDto> items = await PaidPlanItemsAsync(stuck, cancellationToken);
        if (failed.Count > 0)
            items.Add(FailedItem(failed));
        return Result.Success<List<ActionRequiredItemDto>>([
            .. items.Where(item => !dismissedKeys.Contains(item.Id)),
        ]);
    }

    private async Task<List<ComplianceAuditLog>> LastTryOfStuckChannelsAsync(CancellationToken ct)
    {
        List<ComplianceAuditLog> tries = await db
            .ComplianceAuditLogs.AsNoTracking()
            .Where(row =>
                row.RequestType == ChannelPurgeAudit.RequestType
                && db.Channels.IgnoreQueryFilters()
                    .Any(channel => channel.Id == row.BroadcasterId && channel.DeletedAt != null)
            )
            .OrderByDescending(row => row.Id)
            .ToListAsync(ct);
        return [.. tries.DistinctBy(row => row.BroadcasterId)];
    }

    // The operator needs the plan's id at Stripe, so each plan is its own item. A plan that Stripe already set
    // to end charges nobody, so it is an item only when its last day is past and it is still there.
    private async Task<List<ActionRequiredItemDto>> PaidPlanItemsAsync(
        List<ComplianceAuditLog> stuck,
        CancellationToken ct
    )
    {
        Dictionary<Guid, DateTime> refusedAt = stuck
            .Where(row => row.Outcome == ChannelPurgeAudit.PaidPlanRunning)
            .ToDictionary(row => row.BroadcasterId!.Value, row => row.CompletedAt);
        DateTime now = clock.GetUtcNow().UtcDateTime;
        List<Subscription> plans = await db.RunningPaidPlans()
            .AsNoTracking()
            .Where(plan =>
                refusedAt.Keys.Contains(plan.BroadcasterId)
                && (!plan.CancelAtPeriodEnd || plan.CurrentPeriodEnd < now)
            )
            .ToListAsync(ct);
        return [.. plans.Select(plan => PaidPlanItem(plan, refusedAt[plan.BroadcasterId]))];
    }

    public Task<Result<List<string>>> ResolveDismissalKeysAsync(
        Guid channelId,
        string itemId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success<List<string>>([itemId]));

    private static ActionRequiredItemDto FailedItem(List<ComplianceAuditLog> failed)
    {
        DateTime latest = failed.Max(row => row.CompletedAt);
        return Item(
            $"{KeyPrefix}{latest.Ticks}",
            "channel_purge_failed",
            [],
            latest,
            failed.DistinctBy(row => row.BroadcasterId).Count()
        );
    }

    private static ActionRequiredItemDto PaidPlanItem(Subscription plan, DateTime refusedAt) =>
        Item(
            $"{PaidPlanKeyPrefix}{plan.Id}:{refusedAt.Ticks}",
            "channel_purge_paid_plan",
            new() { ["plan"] = plan.StripeSubscriptionId ?? string.Empty },
            refusedAt,
            channels: 1
        );

    private static ActionRequiredItemDto Item(
        string key,
        string kind,
        Dictionary<string, string> parameters,
        DateTime detectedAt,
        int channels
    ) =>
        new(
            Id: key,
            Kind: kind,
            Severity: "warning",
            TitleKey: $"attention_{kind}_title",
            MessageKey: $"attention_{kind}_message",
            Parameters: parameters,
            DetectedAt: detectedAt,
            DeepLinkRoute: DeepLinkRoutes.NoPage,
            SourceUserId: null,
            SourceUserName: null,
            Count: channels,
            QueueItemIds: []
        );
}
