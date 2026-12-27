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
using NomNomzBot.Domain.Billing.Events;
using NomNomzBot.Infrastructure.Billing;
using NomNomzBot.Infrastructure.Content.Billing;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Billing;

/// <summary>Stripe stops charging before our row says that the plan stops.</summary>
public sealed class CancelPlanAtStripeTests
{
    private const string PlanPath = $"/v1/subscriptions/{FakeStripe.PlanId}";
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000000e8");
    private static readonly DateTimeOffset Now = new(2026, 6, 22, 12, 0, 0, TimeSpan.Zero);

    private static readonly CancelSubscriptionRequest AtTheEnd = new(
        AtPeriodEnd: true,
        Reason: null
    );
    private static readonly CancelSubscriptionRequest RightAway = new(
        AtPeriodEnd: false,
        Reason: null
    );

    private readonly FakeStripe _stripe = new();
    private readonly AuthDbContext _db = AuthTestBuilder.NewContext();
    private readonly RecordingEventBus _bus = new();

    private async Task<SubscriptionService> StartAsync(
        string? planId = FakeStripe.PlanId,
        bool hasKey = true
    )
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
        return new(
            _db,
            new BillingTierService(_db, TimeProvider.System, TestTiers.Unsubscribed()),
            _stripe.Gateway(hasKey),
            new ConfigurationBuilder().Build(),
            _bus,
            new FakeTimeProvider(Now)
        );
    }

    private Subscription Row => _db.Subscriptions.AsNoTracking().Single();

    [Fact]
    public async Task Cancel_at_the_end_sets_the_end_at_stripe_once_and_takes_over_its_date()
    {
        SubscriptionService service = await StartAsync();

        await service.CancelAsync(Channel, AtTheEnd);
        Result<SubscriptionDto> repeated = await service.CancelAsync(Channel, AtTheEnd);

        repeated.IsSuccess.Should().BeTrue();
        _stripe.Writes.Should().BeEquivalentTo([$"POST {PlanPath} cancel_at_period_end=true"]);
        _stripe.Keys.Should().ContainSingle(key => key != "");
        Row.CancelAtPeriodEnd.Should().BeTrue();
        Row.Status.Should().Be(SubscriptionStatus.Active);
        Row.CurrentPeriodEnd.Should().Be(FakeStripe.PeriodEnd.UtcDateTime);
        _bus.Published.OfType<SubscriptionCanceledEvent>()
            .Should()
            .ContainSingle(canceled => canceled.EffectiveAt == FakeStripe.PeriodEnd);
    }

    [Fact]
    public async Task Cancel_now_ends_the_subscription_at_stripe_once()
    {
        SubscriptionService service = await StartAsync();

        await service.CancelAsync(Channel, RightAway);
        await service.CancelAsync(Channel, RightAway);

        _stripe.Writes.Should().BeEquivalentTo([$"DELETE {PlanPath}"]);
        _stripe.Keys.Should().ContainSingle();
        Row.Status.Should().Be(SubscriptionStatus.Canceled);
        Row.CanceledAt.Should().Be(Now.UtcDateTime);
        _bus.Published.OfType<SubscriptionCanceledEvent>().Should().ContainSingle();
    }

    [Fact]
    public async Task A_cancel_on_a_channel_that_shares_the_plan_stops_the_charge_and_reaches_all_channels()
    {
        SubscriptionService service = await StartAsync();
        Guid owner = Guid.CreateVersion7();
        (await _db.Channels.SingleAsync()).OwnerUserId = owner;
        Subscription paid = await _db.Subscriptions.SingleAsync();
        Guid kick = Guid.CreateVersion7();
        Guid withoutPlan = Guid.CreateVersion7();
        foreach (Guid other in new[] { kick, withoutPlan })
            _db.Channels.Add(
                new()
                {
                    Id = other,
                    OwnerUserId = owner,
                    ExternalChannelId = other.ToString(),
                    Name = "chan",
                    NameNormalized = "chan",
                }
            );
        Subscription copy = new() { BroadcasterId = kick };
        PlanState.Of(paid).CopyTo(copy);
        _db.Subscriptions.Add(copy);
        await _db.SaveChangesAsync();

        Result<SubscriptionDto> result = await service.CancelAsync(kick, RightAway);

        result.Value.Status.Should().Be("canceled");
        _stripe.Writes.Should().BeEquivalentTo([$"DELETE {PlanPath}"]);
        List<Subscription> plans = await _db.Subscriptions.AsNoTracking().ToListAsync();
        plans
            .Select(plan => plan.BroadcasterId)
            .Should()
            .BeEquivalentTo([Channel, kick], "a cancel gives no plan to a channel without one");
        plans.Should().OnlyContain(plan => plan.Status == SubscriptionStatus.Canceled);
    }

    [Theory]
    [InlineData("canceled")]
    [InlineData("incomplete_expired")]
    public async Task A_plan_that_is_already_over_at_stripe_counts_as_canceled(string status)
    {
        SubscriptionService service = await StartAsync();
        _stripe.Status = status;

        Result<SubscriptionDto> result = await service.CancelAsync(Channel, AtTheEnd);

        result.Value.Status.Should().Be("canceled");
        _stripe.Writes.Should().BeEmpty();
        Row.Status.Should().Be(SubscriptionStatus.Canceled);
    }

    [Fact]
    public async Task An_unpaid_plan_still_exists_at_stripe_and_is_canceled_there()
    {
        SubscriptionService service = await StartAsync();
        _stripe.Status = "unpaid";

        await service.CancelAsync(Channel, RightAway);

        _stripe.Writes.Should().BeEquivalentTo([$"DELETE {PlanPath}"]);
    }

    [Theory]
    [InlineData("refused", true)]
    [InlineData("refused", false)]
    [InlineData("silent", true)]
    [InlineData("silent", false)]
    [InlineData("no key", true)]
    [InlineData("no key", false)]
    public async Task A_cancel_that_stripe_did_not_confirm_leaves_the_plan_running(
        string fault,
        bool atPeriodEnd
    )
    {
        SubscriptionService service = await StartAsync(hasKey: fault != "no key");
        _stripe.Refuses = fault == "refused";
        _stripe.IsSilent = fault == "silent";

        Result<SubscriptionDto> result = await service.CancelAsync(
            Channel,
            new(atPeriodEnd, Reason: null)
        );

        result.ErrorCode.Should().Be("SERVICE_UNAVAILABLE");
        result.ErrorMessage.Should().Contain("Stripe");
        Row.Status.Should().Be(SubscriptionStatus.Active);
        Row.CancelAtPeriodEnd.Should().BeFalse();
        Row.CanceledAt.Should().BeNull();
        _bus.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task A_plan_that_nobody_pays_is_canceled_without_a_stripe_key()
    {
        SubscriptionService service = await StartAsync(planId: null, hasKey: false);

        await service.CancelAsync(Channel, RightAway);

        Row.Status.Should().Be(SubscriptionStatus.Canceled);
    }

    [Fact]
    public async Task Keep_and_cancel_again_reach_stripe_each_with_their_own_key()
    {
        SubscriptionService service = await StartAsync();

        await service.CancelAsync(Channel, AtTheEnd);
        await service.ResumeAsync(Channel);
        Row.CancelAtPeriodEnd.Should().BeFalse();
        await service.CancelAsync(Channel, AtTheEnd);

        _stripe.CancelAtPeriodEnd.Should().BeTrue();
        _stripe.Keys.Should().HaveCount(3).And.OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task Keep_fails_when_the_plan_is_over_at_stripe()
    {
        SubscriptionService service = await StartAsync();
        await service.CancelAsync(Channel, AtTheEnd);
        _stripe.Status = "canceled";

        Result<SubscriptionDto> result = await service.ResumeAsync(Channel);

        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        Row.Status.Should().Be(SubscriptionStatus.Canceled);
    }
}
