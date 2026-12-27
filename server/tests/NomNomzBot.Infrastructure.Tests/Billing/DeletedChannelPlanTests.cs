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
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.DTOs.Billing;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Domain.Billing.Entities;
using NomNomzBot.Domain.Billing.Enums;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Content.Billing;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Tests.Integrations;

namespace NomNomzBot.Infrastructure.Tests.Billing;

/// <summary>
/// Nobody keeps paying for a deleted channel without being told. Runs the production registrations; only the
/// Stripe behind the gateway is faked.
/// </summary>
public sealed class DeletedChannelPlanTests : IAsyncLifetime
{
    private const string EndWrite =
        $"POST /v1/subscriptions/{FakeStripe.PlanId} cancel_at_period_end=True";
    private static readonly DateTime PaidUntil = new(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
    private static readonly HashSet<string> NothingDismissed = [];

    private readonly FakeStripe _stripe = new() { EndsAt = new(PaidUntil) };
    private bool _hasStripeKey = true;
    private ChannelAccessHarness _bot = null!;
    private Guid _channelId;
    private Guid _operatorChannelId;

    public async Task InitializeAsync()
    {
        _bot = await ChannelAccessHarness.StartAsync(services =>
            services.AddScoped<IStripeGateway>(_ => _stripe.Gateway(_hasStripeKey))
        );
        _channelId = await _bot.AddChannelAsync("streamer");
        _operatorChannelId = await _bot.AddChannelAsync("operator");
        await _bot.InScopeAsync<IApplicationDbContext>(async database =>
        {
            await new BillingTierSeeder(database).SeedAsync();
            User platformOwner = await database.Users.SingleAsync(user =>
                user.Username == "operator"
            );
            platformOwner.IsPlatformPrincipal = true;
            // The restore of an onboarded channel refills it from Twitch in the background, past the test's end.
            Channel channel = await database.Channels.SingleAsync(row => row.Id == _channelId);
            channel.IsOnboarded = false;
            await database.SaveChangesAsync();
        });
    }

    public async Task DisposeAsync() => await _bot.DisposeAsync();

    [Fact]
    public async Task Delete_ends_the_plan_at_stripe_after_the_paid_period()
    {
        await AddPlanAsync();

        await DeleteAsync();

        _stripe.Writes.Should().ContainSingle().Which.Should().BeEquivalentTo(EndWrite);
        Subscription plan = await PlanAsync();
        plan.CancelAtPeriodEnd.Should().BeTrue();
        plan.Status.Should().Be(SubscriptionStatus.Active);
        plan.CurrentPeriodEnd.Should().Be(PaidUntil);
        (await DeletedRowAsync()).PaidPlan.Should().Be(Plan(PaidPlanEndStates.Ending));
        (await OperatorItemsAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_leaves_a_gift_alone_and_names_no_plan()
    {
        await AddPlanAsync(stripeId: null);

        (await PreviewAsync()).PaidPlan.Should().BeNull();
        await DeleteAsync();

        _stripe.Writes.Should().BeEmpty();
        (await PlanAsync()).CancelAtPeriodEnd.Should().BeFalse();
        (await DeletedRowAsync()).PaidPlan.Should().BeNull();
        (await OperatorItemsAsync()).Should().BeEmpty();
        (await RestoreAsync()).PaidPlan.Should().BeNull();
    }

    [Theory]
    [InlineData("silent")]
    [InlineData("refuses")]
    [InlineData("no key")]
    public async Task Delete_goes_on_without_stripe_and_the_next_daily_run_ends_the_plan(
        string failure
    )
    {
        await AddPlanAsync();
        BreakStripe(failure);

        await DeleteAsync();

        (await PlanAsync()).CancelAtPeriodEnd.Should().BeFalse("Stripe did not confirm it");
        (await DeletedRowAsync()).PaidPlan.Should().Be(Plan(PaidPlanEndStates.Running));
        ActionRequiredItemDto item = (await OperatorItemsAsync()).Should().ContainSingle().Which;
        item.Kind.Should().Be("channel_purge_paid_plan");
        item.Parameters.Should().Contain("plan", FakeStripe.PlanId);

        RepairStripe();
        _stripe.Writes.Clear();
        await RunDailyCleanupAsync(day: 1);

        _stripe.Writes.Should().ContainSingle().Which.Should().BeEquivalentTo(EndWrite);
        (await DeletedRowAsync()).PaidPlan.Should().Be(Plan(PaidPlanEndStates.Ending));
        (await OperatorItemsAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task A_plan_that_already_ends_is_not_written_again()
    {
        await AddPlanAsync();
        await DeleteAsync();
        await RunDailyCleanupAsync(day: 1);
        await RunDailyCleanupAsync(day: 1);

        _stripe.Writes.Should().ContainSingle();
    }

    [Fact]
    public async Task The_channel_stays_until_stripe_says_that_the_plan_is_over()
    {
        await AddPlanAsync();
        await DeleteAsync();
        _stripe.IsSilent = true;

        await RunDailyCleanupAsync(day: 10);
        (await OperatorItemsAsync()).Should().BeEmpty("the plan ends by itself later");
        await RunDailyCleanupAsync(day: 21);
        (await HasChannelAsync()).Should().BeTrue("Stripe never confirmed the end");
        ActionRequiredItemDto item = (await OperatorItemsAsync())
            .Should()
            .ContainSingle("the end date is over and Stripe did not say that the plan is")
            .Which;
        item.Parameters.Should().Contain("plan", FakeStripe.PlanId);

        _stripe.IsSilent = false;
        _stripe.Status = "canceled";
        await RunDailyCleanupAsync(day: 1);
        (await HasChannelAsync()).Should().BeFalse();
        (await OperatorItemsAsync()).Should().BeEmpty();
    }

    [Theory]
    [InlineData(false, PaidPlanEndStates.Running)]
    [InlineData(true, PaidPlanEndStates.Ending)]
    public async Task The_delete_dialog_names_the_plan_and_its_last_day(bool isEnding, string state)
    {
        await AddPlanAsync(isEnding: isEnding);

        (await PreviewAsync()).PaidPlan.Should().Be(Plan(state));
        _stripe.Writes.Should().BeEmpty();
    }

    [Fact]
    public async Task Restore_does_not_start_the_plan_again_and_says_when_it_ends()
    {
        await AddPlanAsync();
        await DeleteAsync();
        _stripe.Writes.Clear();

        ChannelRestoredDto restored = await RestoreAsync();

        restored.PaidPlan.Should().Be(Plan(PaidPlanEndStates.Ending));
        _stripe.Writes.Should().BeEmpty();
        (await PlanAsync()).CancelAtPeriodEnd.Should().BeTrue();
    }

    [Fact]
    public async Task Restore_says_that_the_plan_ended_while_the_channel_was_deleted()
    {
        await AddPlanAsync();
        await DeleteAsync();
        _stripe.Status = "canceled";
        await RunDailyCleanupAsync(day: 20);

        ChannelRestoredDto restored = await RestoreAsync();

        restored
            .PaidPlan.Should()
            .Be(
                new PaidPlanEndDto(
                    "Pro",
                    PaidPlanEndStates.Ended,
                    _bot.Clock.GetUtcNow().UtcDateTime
                )
            );
    }

    [Fact]
    public async Task Restore_says_that_a_plan_still_runs_and_the_operator_has_nothing_left_to_do()
    {
        await AddPlanAsync();
        _stripe.IsSilent = true;
        await DeleteAsync();
        _stripe.IsSilent = false;

        ChannelRestoredDto restored = await RestoreAsync();
        await RunDailyCleanupAsync(day: 1);

        restored.PaidPlan.Should().Be(Plan(PaidPlanEndStates.Running));
        _stripe.Writes.Should().BeEmpty("the channel is back and its plan is wanted");
        (await OperatorItemsAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task A_plan_that_was_over_before_the_delete_is_not_named()
    {
        await AddPlanAsync(SubscriptionStatus.Canceled);

        (await PreviewAsync()).PaidPlan.Should().BeNull();
        await DeleteAsync();

        _stripe.Writes.Should().BeEmpty();
        (await DeletedRowAsync()).PaidPlan.Should().BeNull();
        (await RestoreAsync()).PaidPlan.Should().BeNull();
    }

    [Fact]
    public async Task A_gift_after_a_plan_that_is_over_counts_as_a_gift()
    {
        await AddPlanAsync(SubscriptionStatus.Canceled);

        Guid tierId = (await PlanAsync()).TierId;
        Result<SubscriptionDto> granted = await _bot.InScopeAsync<
            ISubscriptionService,
            Result<SubscriptionDto>
        >(plans =>
            plans.GrantTierAsync(_channelId, tierId, isInviteOnlyGrant: true, actorUserId: null)
        );

        granted.IsSuccess.Should().BeTrue(granted.ErrorMessage);
        (await PlanAsync()).StripeSubscriptionId.Should().BeNull();
        (await PreviewAsync()).PaidPlan.Should().BeNull();
    }

    [Fact]
    public async Task A_gift_over_a_plan_that_runs_keeps_the_way_to_stop_it()
    {
        await AddPlanAsync();
        Guid tierId = (await PlanAsync()).TierId;
        await _bot.InScopeAsync<ISubscriptionService>(plans =>
            plans.GrantTierAsync(_channelId, tierId, isInviteOnlyGrant: true, actorUserId: null)
        );

        await DeleteAsync();

        _stripe.Writes.Should().ContainSingle().Which.Should().BeEquivalentTo(EndWrite);
    }

    private static PaidPlanEndDto Plan(string state) => new("Pro", state, PaidUntil);

    private void BreakStripe(string failure)
    {
        _stripe.IsSilent = failure == "silent";
        _stripe.Refuses = failure == "refuses";
        _hasStripeKey = failure != "no key";
    }

    private void RepairStripe() => BreakStripe("none");

    private Task AddPlanAsync(
        SubscriptionStatus status = SubscriptionStatus.Active,
        string? stripeId = FakeStripe.PlanId,
        bool isEnding = false
    ) =>
        _bot.InScopeAsync<IApplicationDbContext>(async database =>
        {
            BillingTier pro = await database.BillingTiers.SingleAsync(tier => tier.Key == "pro");
            database.Subscriptions.Add(
                new()
                {
                    BroadcasterId = _channelId,
                    TierId = pro.Id,
                    Status = status,
                    StripeSubscriptionId = stripeId,
                    CurrentPeriodEnd = PaidUntil,
                    CancelAtPeriodEnd = isEnding,
                    CanceledAt = status switch
                    {
                        SubscriptionStatus.Canceled => PaidUntil.AddYears(-1),
                        _ => null,
                    },
                }
            );
            await database.SaveChangesAsync();
        });

    private Task<Subscription> PlanAsync() =>
        _bot.InScopeAsync<IApplicationDbContext, Subscription>(database =>
            database.Subscriptions.IgnoreQueryFilters().AsNoTracking().SingleAsync()
        );

    private Task<bool> HasChannelAsync() =>
        _bot.InScopeAsync<IApplicationDbContext, bool>(database =>
            database.Channels.IgnoreQueryFilters().AnyAsync(row => row.Id == _channelId)
        );

    private Task<Guid> OwnerIdAsync() =>
        _bot.InScopeAsync<IApplicationDbContext, Guid>(database =>
            database
                .Channels.IgnoreQueryFilters()
                .Where(row => row.Id == _channelId)
                .Select(row => row.OwnerUserId)
                .SingleAsync()
        );

    private async Task<ChannelDeletePreviewDto> PreviewAsync() =>
        ChannelAccessHarness.Ok(
            await _bot.InScopeAsync<IChannelDeletePreviewService, Result<ChannelDeletePreviewDto>>(
                previews => previews.PreviewAsync(_channelId.ToString())
            )
        );

    private async Task DeleteAsync()
    {
        Result deleted = await _bot.InScopeAsync<IChannelService, Result>(channels =>
            channels.DeleteAsync(_channelId.ToString())
        );
        deleted.IsSuccess.Should().BeTrue(deleted.ErrorMessage);
    }

    private async Task<ChannelRestoredDto> RestoreAsync()
    {
        Guid ownerId = await OwnerIdAsync();
        return ChannelAccessHarness.Ok(
            await _bot.InScopeAsync<IChannelService, Result<ChannelRestoredDto>>(channels =>
                channels.RestoreAsync(_channelId.ToString(), ownerId)
            )
        );
    }

    private async Task<ChannelSummaryDto> DeletedRowAsync()
    {
        Guid ownerId = await OwnerIdAsync();
        Result<PagedList<ChannelSummaryDto>> deleted = await _bot.InScopeAsync<
            IChannelService,
            Result<PagedList<ChannelSummaryDto>>
        >(channels => channels.GetDeletedChannelsAsync(ownerId.ToString(), new(1, 10)));
        return ChannelAccessHarness.Ok(deleted).Items.Should().ContainSingle().Which;
    }

    /// <summary>The daily run, this many days after the last step.</summary>
    private Task RunDailyCleanupAsync(int day)
    {
        _bot.Clock.Advance(TimeSpan.FromDays(day));
        return _bot.InScopeAsync<ChannelPurgeService>(purge =>
            purge.PurgeDueAsync(CancellationToken.None)
        );
    }

    private Task<List<ActionRequiredItemDto>> OperatorItemsAsync() =>
        _bot.InScopeAsync<IServiceProvider, List<ActionRequiredItemDto>>(async services =>
        {
            IActionRequiredSource source = services
                .GetServices<IActionRequiredSource>()
                .Single(candidate => candidate.SourceKey == "channel_purge");
            return ChannelAccessHarness.Ok(
                await source.GetItemsAsync(_operatorChannelId, NothingDismissed)
            );
        });
}
