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
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Billing;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// A new channel of a streamer who already has one: it starts with the plan, the gifts and the suspension of
/// the main channel. Later changes reach it through <see cref="OwnerPlans"/> and <see cref="OwnerGifts"/>.
/// </summary>
internal static class NewOwnedChannel
{
    /// <summary>Call it before the new channel is added. Nothing is saved here.</summary>
    public static async Task FollowOwnerAsync(
        this IApplicationDbContext db,
        Channel channel,
        DateTime now,
        CancellationToken ct
    )
    {
        List<Channel> owned = await db
            .Channels.IgnoreQueryFilters()
            .AsNoTracking()
            .OwnedBy(channel.OwnerUserId)
            .ToListAsync(ct);
        // A deleted channel counts only when no other is left: deleting it does not lift a suspension.
        Channel? main = owned.OrderBy(other => other.DeletedAt is not null).FirstOrDefault();
        if (main is null)
            return;

        if (main.SuspendedAt is not null)
        {
            channel.Status = main.Status;
            channel.SuspendedAt = main.SuspendedAt;
            channel.SuspendedReason = main.SuspendedReason;
        }
        if (main.DeletedAt is not null)
            return;

        channel.BillingTierKey = main.BillingTierKey;
        await db.CopyPlanAsync(main.Id, channel.Id, now, ct);
        await db.CopyGiftsAsync(main.Id, channel.Id, now, ct);
    }

    /// <summary>Takes an unsaved new channel back out, with the plan and the gifts it was given.</summary>
    public static void ForgetNewChannel(this IApplicationDbContext db, Channel channel)
    {
        List<Subscription> plans = db
            .Subscriptions.Local.Where(plan => plan.BroadcasterId == channel.Id)
            .ToList();
        List<EntitlementGrant> gifts = db
            .EntitlementGrants.Local.Where(gift => gift.BroadcasterId == channel.Id)
            .ToList();
        db.Subscriptions.RemoveRange(plans);
        db.EntitlementGrants.RemoveRange(gifts);
        // Not removed: one of them can be the saved connection of the channel that won. The next save reads them again.
        foreach (PlatformConnection connection in db.PlatformConnections.Local.ToList())
            db.PlatformConnections.Entry(connection).State = EntityState.Detached;
        db.Channels.Remove(channel);
    }

    private static async Task CopyPlanAsync(
        this IApplicationDbContext db,
        Guid fromChannelId,
        Guid toChannelId,
        DateTime now,
        CancellationToken ct
    )
    {
        Subscription? plan = await db
            .Subscriptions.IgnoreQueryFilters()
            .AsNoTracking()
            .WhereLive(now)
            .FirstOrDefaultAsync(row => row.BroadcasterId == fromChannelId, ct);
        if (plan is null)
            return;

        Subscription copy = new() { BroadcasterId = toChannelId };
        PlanState.Of(plan).CopyTo(copy);
        db.Subscriptions.Add(copy);
    }

    private static async Task CopyGiftsAsync(
        this IApplicationDbContext db,
        Guid fromChannelId,
        Guid toChannelId,
        DateTime now,
        CancellationToken ct
    )
    {
        List<EntitlementGrant> gifts = await db
            .EntitlementGrants.IgnoreQueryFilters()
            .AsNoTracking()
            .WhereLive(now)
            .Where(gift => gift.BroadcasterId == fromChannelId)
            .ToListAsync(ct);
        db.EntitlementGrants.AddRange(gifts.Select(gift => gift.CopyFor(toChannelId)));
    }
}
