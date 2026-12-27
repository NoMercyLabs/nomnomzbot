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
using NomNomzBot.Application.Contracts.Webhooks;
using NomNomzBot.Domain.Webhooks.Entities;
using NomNomzBot.Domain.Webhooks.Enums;

namespace NomNomzBot.Infrastructure.Webhooks;

/// <summary>
/// The retry-drain core (webhooks.md §3.7) — the testable unit behind <c>WebhookDeliveryWorker</c>. Scans the
/// <c>(Status, NextRetryAt)</c> index for failed deliveries now due and for pending ones a crash left behind, claims
/// each and re-attempts it through the dispatcher under the same <c>webhook-id</c>, so a receiver recognizes a
/// delivery that arrived just before the crash. A pending one older than a day is closed as failed instead.
/// Returns the count processed.
/// </summary>
public sealed class WebhookRetryProcessor(
    IApplicationDbContext db,
    IOutboundWebhookDispatcher dispatcher,
    TimeProvider clock
)
{
    // Longer than one send can take (the HTTP client gives up after 100 seconds), so no running send is taken over.
    private static readonly TimeSpan SendWindow = TimeSpan.FromMinutes(5);

    // An event that arrives days late does harm, so an abandoned delivery is only sent again within this time.
    private static readonly TimeSpan ResendLimit = TimeSpan.FromHours(24);

    private const string TooOldReason =
        "Not sent again: the bot stopped during this delivery, more than 24 hours ago.";

    public async Task<int> ProcessDueAsync(int batchSize, CancellationToken ct = default)
    {
        DateTime now = clock.GetUtcNow().UtcDateTime;
        await CloseTooOldAsync(now, ct);

        DateTime abandonedBefore = now - SendWindow;
        List<OutboundWebhookDelivery> due = await db
            .OutboundWebhookDeliveries.Where(d =>
                (
                    (
                        d.Status == WebhookDeliveryStatus.Failed
                        || d.Status == WebhookDeliveryStatus.Pending
                    )
                    && d.NextRetryAt != null
                    && d.NextRetryAt <= now
                )
                || (
                    d.Status == WebhookDeliveryStatus.Pending
                    && d.NextRetryAt == null
                    && d.CreatedAt <= abandonedBefore
                )
            )
            .OrderBy(d => d.NextRetryAt ?? d.CreatedAt)
            .Take(batchSize)
            .ToListAsync(ct);

        int processed = 0;
        foreach (OutboundWebhookDelivery delivery in due)
        {
            if (!await ClaimAsync(delivery, ct))
                continue;

            await dispatcher.AttemptDeliveryAsync(delivery, ct);
            processed++;
        }
        return processed;
    }

    /// <summary>
    /// Marks abandoned deliveries past the limit as failed, with no retry time. One that is claimed right now is left
    /// to its send.
    /// </summary>
    private async Task CloseTooOldAsync(DateTime now, CancellationToken ct)
    {
        DateTime tooOldBefore = now - ResendLimit;
        await db
            .OutboundWebhookDeliveries.Where(d =>
                d.Status == WebhookDeliveryStatus.Pending
                && d.CreatedAt <= tooOldBefore
                && (d.NextRetryAt == null || d.NextRetryAt <= now)
            )
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(d => d.Status, WebhookDeliveryStatus.Failed)
                        .SetProperty(d => d.NextRetryAt, (DateTime?)null)
                        .SetProperty(d => d.Error, TooOldReason),
                ct
            );
    }

    /// <summary>
    /// Takes the delivery for this attempt in one database write, so a second instance never sends it too. When this
    /// process dies during the send, the delivery is due again after the window.
    /// </summary>
    private async Task<bool> ClaimAsync(OutboundWebhookDelivery delivery, CancellationToken ct)
    {
        int seenAttempt = delivery.Attempt;
        int nextAttempt = seenAttempt + 1;
        WebhookDeliveryStatus seenStatus = delivery.Status;
        DateTime claimedUntil = clock.GetUtcNow().UtcDateTime + SendWindow;
        int claimed = await db
            .OutboundWebhookDeliveries.Where(d =>
                d.Id == delivery.Id && d.Attempt == seenAttempt && d.Status == seenStatus
            )
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(d => d.Attempt, nextAttempt)
                        .SetProperty(d => d.NextRetryAt, claimedUntil),
                ct
            );
        if (claimed == 0)
            return false;

        // The bulk write bypasses the tracked row; keep both the same.
        delivery.Attempt = nextAttempt;
        delivery.NextRetryAt = claimedUntil;
        return true;
    }
}
