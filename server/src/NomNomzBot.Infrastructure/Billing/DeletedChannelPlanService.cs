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
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.DTOs.Billing;
using NomNomzBot.Domain.Billing.Entities;
using NomNomzBot.Domain.Billing.Enums;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Billing;

/// <inheritdoc cref="IDeletedChannelPlanService"/>
public sealed class DeletedChannelPlanService(
    IApplicationDbContext db,
    IStripeGateway stripe,
    TimeProvider clock,
    ILogger<DeletedChannelPlanService> logger
) : IDeletedChannelPlanService
{
    public async Task<IReadOnlyDictionary<Guid, PaidPlanEndDto>> ReadAsync(
        IReadOnlyCollection<Guid> channelIds,
        CancellationToken cancellationToken = default
    )
    {
        var rows = await (
            from plan in db.StripePlans()
            join channel in db.Channels.IgnoreQueryFilters() on plan.BroadcasterId equals channel.Id
            join tier in db.BillingTiers.IgnoreQueryFilters() on plan.TierId equals tier.Id
            where
                channelIds.Contains(channel.Id)
                && (
                    plan.Status != SubscriptionStatus.Canceled
                    || plan.CanceledAt >= channel.DeletedAt
                )
            select new { Plan = plan, tier.DisplayName }
        ).ToListAsync(cancellationToken);

        // A plan that can still charge is never hidden behind one that is over.
        return rows.OrderBy(row => row.Plan.Status == SubscriptionStatus.Canceled)
            .DistinctBy(row => row.Plan.BroadcasterId)
            .ToDictionary(row => row.Plan.BroadcasterId, row => ToDto(row.Plan, row.DisplayName));
    }

    public async Task StopAsync(Guid channelId, CancellationToken cancellationToken = default)
    {
        Channel? channel = await DeletedChannels()
            .FirstOrDefaultAsync(row => row.Id == channelId, cancellationToken);
        if (channel is not null)
            await StopPlansAsync(channel, cancellationToken);
    }

    public async Task StopAllAsync(CancellationToken cancellationToken = default)
    {
        List<Channel> channels = await DeletedChannels()
            .Where(row => db.RunningPaidPlans().Any(plan => plan.BroadcasterId == row.Id))
            .ToListAsync(cancellationToken);
        foreach (Channel channel in channels)
            await StopPlansAsync(channel, cancellationToken);
    }

    private IQueryable<Channel> DeletedChannels() =>
        db.Channels.IgnoreQueryFilters().AsNoTracking().Where(channel => channel.DeletedAt != null);

    // A plan that is already set to end is asked for too: that is how we learn that it is over when Stripe's
    // own message about it never came.
    private async Task StopPlansAsync(Channel channel, CancellationToken ct)
    {
        List<Subscription> plans = await db.RunningPaidPlans()
            .Where(plan => plan.BroadcasterId == channel.Id)
            .ToListAsync(ct);
        foreach (Subscription plan in plans)
        {
            Result<StripePlanStateDto> answer = await stripe.SetCancelAtPeriodEndAsync(
                plan.StripeSubscriptionId!,
                cancel: true,
                ct
            );
            DateTime now = clock.GetUtcNow().UtcDateTime;
            if (answer.IsSuccess)
            {
                PlanState before = PlanState.Of(plan);
                plan.Follow(answer.Value, now);
                // The owner's other channels share this plan, and nobody pays for it after its end.
                await db.SharePlanAsync(plan, before, ct);
            }
            else
                RecordFailure(channel, plan, answer.ErrorMessage, now);
            await db.SaveChangesAsync(ct);
        }
    }

    // The operator's notice reads this row.
    private void RecordFailure(Channel channel, Subscription plan, string? reason, DateTime now)
    {
        logger.LogError(
            "Stripe did not confirm that plan {Plan} of deleted channel {ChannelId} ends: {Reason} The daily cleanup tries again.",
            plan.StripeSubscriptionId,
            channel.Id,
            reason
        );
        db.ComplianceAuditLogs.Add(
            ChannelPurgeAudit.NewRow(
                channel.Id,
                channel.Provider,
                channel.ExternalChannelId,
                ChannelPurgeAudit.PaidPlanRunning,
                [],
                now
            )
        );
    }

    private static PaidPlanEndDto ToDto(Subscription plan, string tierName) =>
        plan switch
        {
            { Status: SubscriptionStatus.Canceled } => new(
                tierName,
                PaidPlanEndStates.Ended,
                plan.CanceledAt
            ),
            { CancelAtPeriodEnd: true } => new(
                tierName,
                PaidPlanEndStates.Ending,
                plan.CurrentPeriodEnd
            ),
            _ => new(tierName, PaidPlanEndStates.Running, plan.CurrentPeriodEnd),
        };
}
