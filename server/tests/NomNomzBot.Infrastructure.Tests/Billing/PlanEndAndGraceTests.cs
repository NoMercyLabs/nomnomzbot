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

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Billing;
using NomNomzBot.Domain.Billing.Entities;
using NomNomzBot.Domain.Billing.Enums;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Billing;
using NomNomzBot.Infrastructure.Content.Billing;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Billing;

/// <summary>A canceled plan stops on its end date, and a failed payment keeps the plan until the grace date.</summary>
public sealed class PlanEndAndGraceTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000000e9");
    private static readonly DateTimeOffset Now = new(2026, 6, 22, 12, 0, 0, TimeSpan.Zero);
    private static readonly CancelSubscriptionRequest AtTheEnd = new(
        AtPeriodEnd: true,
        Reason: null
    );

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly AuthDbContext _db = AuthTestBuilder.NewContext();
    private readonly BillingTierService _tiers;
    private readonly SubscriptionService _plans;

    public PlanEndAndGraceTests()
    {
        _tiers = new(_db, _clock, TestTiers.Unsubscribed());
        _plans = new(
            _db,
            _tiers,
            new FakeStripe().Gateway(hasKey: true),
            new ConfigurationBuilder().Build(),
            new RecordingEventBus(),
            _clock
        );
    }

    private Subscription Row => _db.Subscriptions.AsNoTracking().Single();

    [Fact]
    public async Task A_granted_plan_that_is_canceled_stops_on_its_end_date_and_cannot_be_kept_after_it()
    {
        await StartProAsync(planId: null);
        await _plans.CancelAsync(Channel, AtTheEnd);
        Row.CurrentPeriodEnd.Should().Be(Now.UtcDateTime.AddMonths(1));

        _clock.SetUtcNow(Now.AddMonths(1).AddMinutes(-1));
        (await TierKeyAsync()).Should().Be("pro");

        _clock.SetUtcNow(Now.AddMonths(1));
        (await TierKeyAsync()).Should().Be("base");
        Result<SubscriptionDto> kept = await _plans.ResumeAsync(Channel);

        kept.ErrorCode.Should().Be("VALIDATION_FAILED");
        Row.Status.Should().Be(SubscriptionStatus.Canceled);
        (await TierKeyAsync()).Should().Be("base");
    }

    [Fact]
    public async Task A_plan_granted_after_a_cancel_has_no_end_date()
    {
        Guid proId = await StartProAsync(planId: null);
        await _plans.CancelAsync(Channel, AtTheEnd);

        await _plans.GrantTierAsync(Channel, proId, isInviteOnlyGrant: false, actorUserId: null);
        _clock.SetUtcNow(Now.AddYears(1));

        (await TierKeyAsync()).Should().Be("pro");
        (await _plans.GetSubscriptionAsync(Channel)).Value.Status.Should().Be("active");
    }

    [Fact]
    public async Task A_failed_payment_keeps_the_plan_for_seven_days_counted_from_the_first_failure()
    {
        await StartProAsync(FakeStripe.PlanId);
        await PayAsync("invoice.payment_failed", "open");
        await FallBehindAsync();

        _clock.SetUtcNow(Now.AddDays(3));
        await PayAsync("invoice.payment_failed", "open");

        Row.GracePeriodEndsAt.Should().Be(Now.UtcDateTime.AddDays(7));
        _clock.SetUtcNow(Now.AddDays(7).AddMinutes(-1));
        (await TierKeyAsync()).Should().Be("pro");
        _clock.SetUtcNow(Now.AddDays(7));
        (await TierKeyAsync()).Should().Be("base");
    }

    [Fact]
    public async Task A_paid_invoice_ends_the_grace_period_and_the_plan_runs_on()
    {
        await StartProAsync(FakeStripe.PlanId);
        await PayAsync("invoice.payment_failed", "open");
        await FallBehindAsync();

        await PayAsync("invoice.paid", "paid");
        // Stripe can deliver the old failure after the payment.
        await PayAsync("invoice.payment_failed", "open");

        Row.GracePeriodEndsAt.Should().BeNull();
        Row.Status.Should().Be(SubscriptionStatus.Active);
        _clock.SetUtcNow(Now.AddDays(8));
        (await TierKeyAsync()).Should().Be("pro");
    }

    private async Task<Guid> StartProAsync(string? planId)
    {
        await new BillingTierSeeder(_db).SeedAsync();
        await _db.SaveChangesAsync();
        BillingTier pro = await _db.BillingTiers.FirstAsync(tier => tier.Key == "pro");
        _db.Channels.Add(
            new()
            {
                Id = Channel,
                TwitchChannelId = "t1",
                Name = "chan",
                NameNormalized = "chan",
                DeploymentMode = AuthEnums.DeploymentMode.Saas,
            }
        );
        _db.Subscriptions.Add(
            new()
            {
                BroadcasterId = Channel,
                TierId = pro.Id,
                Status = SubscriptionStatus.Active,
                StripeSubscriptionId = planId,
            }
        );
        await _db.SaveChangesAsync();
        return pro.Id;
    }

    private async Task<string> TierKeyAsync() =>
        (await _tiers.GetEntitlementAsync(Channel)).Value.TierKey;

    /// <summary>The status report that Stripe sends beside a failed payment.</summary>
    private Task<Result> FallBehindAsync() =>
        _plans.ApplyStripeSubscriptionEventAsync(
            new(
                "evt_behind",
                "customer.subscription.updated",
                "cus_1",
                FakeStripe.PlanId,
                null,
                "past_due",
                Now,
                Now.AddMonths(1),
                null,
                false
            )
        );

    private Task<Result> PayAsync(string eventType, string status) =>
        _plans.ApplyStripeInvoiceEventAsync(
            new(
                $"evt_{eventType}",
                eventType,
                "in_1",
                "cus_1",
                FakeStripe.PlanId,
                Number: null,
                status,
                AmountDueCents: 500,
                AmountPaidCents: status == "paid" ? 500 : 0,
                "eur",
                PeriodStart: null,
                PeriodEnd: null,
                Now,
                PaidAt: null,
                HostedInvoiceUrl: null,
                DueAt: null
            )
        );
}
