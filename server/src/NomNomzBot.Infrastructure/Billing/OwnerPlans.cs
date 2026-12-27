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
using NomNomzBot.Domain.Billing.Entities;
using NomNomzBot.Domain.Billing.Enums;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Billing;

/// <summary>What a plan gives and until when. Two channels with an equal state are on the same plan.</summary>
internal sealed record PlanState(
    Guid TierId,
    SubscriptionStatus Status,
    DateTime? CurrentPeriodStart,
    DateTime? CurrentPeriodEnd,
    DateTime? TrialEndsAt,
    DateTime? GracePeriodEndsAt,
    bool CancelAtPeriodEnd,
    DateTime? CanceledAt,
    bool IsInviteOnlyGrant
)
{
    public static PlanState Of(Subscription plan) =>
        new(
            plan.TierId,
            plan.Status,
            plan.CurrentPeriodStart,
            plan.CurrentPeriodEnd,
            plan.TrialEndsAt,
            plan.GracePeriodEndsAt,
            plan.CancelAtPeriodEnd,
            plan.CanceledAt,
            plan.IsInviteOnlyGrant
        );

    public void CopyTo(Subscription plan)
    {
        plan.TierId = TierId;
        plan.Status = Status;
        plan.CurrentPeriodStart = CurrentPeriodStart;
        plan.CurrentPeriodEnd = CurrentPeriodEnd;
        plan.TrialEndsAt = TrialEndsAt;
        plan.GracePeriodEndsAt = GracePeriodEndsAt;
        plan.CancelAtPeriodEnd = CancelAtPeriodEnd;
        plan.CanceledAt = CanceledAt;
        plan.IsInviteOnlyGrant = IsInviteOnlyGrant;
    }
}

/// <summary>A changed plan and the tier it had before; null when the channel had no plan.</summary>
internal sealed record SharedPlan(Subscription Plan, Guid? OldTierId);

/// <summary>
/// One plan for all channels of a streamer. A change is written to every channel when it happens, so channels
/// that already differed keep what they have until the next change.
/// </summary>
internal static class OwnerPlans
{
    /// <summary>
    /// Copies a changed plan to the owner's other channels, unsaved, and returns the copies. A new tier
    /// (<paramref name="before"/> is null for a grant) reaches all of them; a new date or status only those that
    /// were on this same plan. A channel that pays for its own plan keeps it.
    /// </summary>
    public static async Task<List<SharedPlan>> SharePlanAsync(
        this IApplicationDbContext db,
        Subscription plan,
        PlanState? before,
        CancellationToken ct
    )
    {
        PlanState now = PlanState.Of(plan);
        if (now == before)
            return [];

        List<Channel> channels = await db.OtherChannelsOfOwnerAsync(plan.BroadcasterId, ct);
        Dictionary<Guid, Subscription> plans = await db.PlansOfAsync(channels, ct);
        bool isNewTier = before?.TierId != now.TierId;
        List<SharedPlan> copies = [];
        foreach (Channel channel in channels)
        {
            Subscription? copy = plans.GetValueOrDefault(channel.Id);
            bool isOnThisPlan = copy is not null && PlanState.Of(copy) == before;
            if (PaysForItself(copy) || (!isNewTier && !isOnThisPlan))
                continue;

            Guid? oldTierId = copy?.TierId;
            if (copy is null)
            {
                copy = new() { BroadcasterId = channel.Id };
                db.Subscriptions.Add(copy);
            }
            copy.StripeSubscriptionId = null;
            now.CopyTo(copy);
            copies.Add(new(copy, oldTierId));
        }
        return copies;
    }

    /// <summary>
    /// The plan the owner pays for on another channel when this one is its copy; null otherwise. Stripe is asked
    /// about that plan: ending only the copy would leave the streamer paying.
    /// </summary>
    public static async Task<Subscription?> PaidOriginalOfAsync(
        this IApplicationDbContext db,
        Subscription copy,
        CancellationToken ct
    )
    {
        List<Channel> channels = await db.OtherChannelsOfOwnerAsync(copy.BroadcasterId, ct);
        Dictionary<Guid, Subscription> plans = await db.PlansOfAsync(channels, ct);
        PlanState state = PlanState.Of(copy);
        return plans.Values.FirstOrDefault(plan =>
            PaysForItself(plan) && PlanState.Of(plan) == state
        );
    }

    private static bool PaysForItself(Subscription? plan) =>
        plan is not null && !plan.IsLocal() && plan.Status != SubscriptionStatus.Canceled;

    private static async Task<Dictionary<Guid, Subscription>> PlansOfAsync(
        this IApplicationDbContext db,
        List<Channel> channels,
        CancellationToken ct
    )
    {
        List<Guid> ids = [.. channels.Select(channel => channel.Id)];
        List<Subscription> plans = await db
            .Subscriptions.IgnoreQueryFilters()
            .Where(plan => plan.DeletedAt == null && ids.Contains(plan.BroadcasterId))
            .ToListAsync(ct);
        return plans
            .GroupBy(plan => plan.BroadcasterId)
            .ToDictionary(group => group.Key, group => group.First());
    }
}
