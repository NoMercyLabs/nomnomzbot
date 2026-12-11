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
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.YouTube;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// Proves the home screen's supporter-money number is honest: a single-currency day sums to its minor-unit
/// total; a MIXED-currency day reports null (a cross-currency sum is meaningless, and the event count still
/// shows); amount-less events (a TreatStream treat) never invent money and don't block the total of the
/// events that do carry amounts. Also proves <c>platformsLive</c> is owner-scoped: it aggregates the
/// owner's own live platform presences and never leaks another streamer's live state.
/// </summary>
public sealed class DashboardStatsAggregationTests
{
    [Fact]
    public void SingleCurrencyDay_SumsToItsMinorUnitTotal()
    {
        (long? amount, string? currency) = DashboardController.AggregateSupporterAmounts([
            (500, "USD"),
            (1337, "usd"),
            (null, null),
        ]);

        amount.Should().Be(1837, "500 + 1337 minor units, case-insensitive same currency");
        currency.Should().Be("USD");
    }

    [Fact]
    public void MixedCurrencyDay_ReportsNull_NeverACrossCurrencySum()
    {
        (long? amount, string? currency) = DashboardController.AggregateSupporterAmounts([
            (500, "USD"),
            (500, "EUR"),
        ]);

        amount.Should().BeNull();
        currency.Should().BeNull();
    }

    [Fact]
    public void AmountlessDay_ReportsNull_NeverZeroMoney()
    {
        // e.g. only TreatStream treats today — items, not money.
        (long? amount, string? currency) = DashboardController.AggregateSupporterAmounts([
            (null, null),
            (null, null),
        ]);

        amount.Should().BeNull();
        currency.Should().BeNull();
    }

    [Fact]
    public void EmptyDay_ReportsNull()
    {
        (long? amount, string? currency) = DashboardController.AggregateSupporterAmounts([]);

        amount.Should().BeNull();
        currency.Should().BeNull();
    }

    // ─── platformsLive — owner-scoped live aggregation ───

    private static readonly Guid Tenant = Guid.Parse("019a0000-0000-7000-8000-0000000000a1");
    private static readonly Guid Owner = Guid.Parse("019a0000-0000-7000-8000-0000000000a9");
    private static readonly Guid OtherOwner = Guid.Parse("019a0000-0000-7000-8000-0000000000b9");

    private static Channel Presence(Guid id, Guid owner, string provider, bool isLive) =>
        new()
        {
            Id = id,
            OwnerUserId = owner,
            Provider = provider,
            ExternalChannelId = id.ToString("N"),
            Name = $"ch-{provider}",
            NameNormalized = $"ch-{provider}",
            IsOnboarded = true,
            DeploymentMode = AuthEnums.DeploymentMode.Saas,
            BillingTierKey = "free",
            IsLive = isLive,
        };

    [Fact]
    public async Task PlatformsLive_aggregates_only_the_owners_live_presences()
    {
        ApiTestDbContext db = ApiTestDbContext.New();
        db.Channels.AddRange(
            Presence(Tenant, Owner, AuthEnums.Platform.Twitch, isLive: true),
            Presence(Guid.NewGuid(), Owner, AuthEnums.Platform.YouTube, isLive: true),
            Presence(Guid.NewGuid(), Owner, AuthEnums.Platform.Kick, isLive: false),
            // Another streamer live on Kick — must never leak into this owner's answer.
            Presence(Guid.NewGuid(), OtherOwner, AuthEnums.Platform.Kick, isLive: true)
        );
        await db.SaveChangesAsync();

        List<string> live = await DashboardController.ResolvePlatformsLiveAsync(
            db,
            Tenant,
            CancellationToken.None
        );

        live.Should().Equal("twitch", "youtube");
    }

    [Fact]
    public async Task PlatformsLive_is_empty_when_the_owner_is_fully_offline()
    {
        ApiTestDbContext db = ApiTestDbContext.New();
        db.Channels.AddRange(
            Presence(Tenant, Owner, AuthEnums.Platform.Twitch, isLive: false),
            Presence(Guid.NewGuid(), Owner, AuthEnums.Platform.YouTube, isLive: false)
        );
        await db.SaveChangesAsync();

        List<string> live = await DashboardController.ResolvePlatformsLiveAsync(
            db,
            Tenant,
            CancellationToken.None
        );

        live.Should().BeEmpty();
    }

    // ─── youTubeQuotaRemaining — only for a channel with a YouTube connection ───

    private static IntegrationConnection YouTubeConnection(string status) =>
        new()
        {
            BroadcasterId = Tenant,
            Provider = AuthEnums.IntegrationProvider.YouTube,
            Status = status,
        };

    [Fact]
    public async Task YouTubeQuota_reports_the_budget_remainder_for_a_connected_channel()
    {
        ApiTestDbContext db = ApiTestDbContext.New();
        db.IntegrationConnections.Add(YouTubeConnection(AuthEnums.IntegrationStatus.Connected));
        await db.SaveChangesAsync();
        IYouTubeQuotaBudget budget = Substitute.For<IYouTubeQuotaBudget>();
        budget.RemainingUnits.Returns(8_400);

        int? remaining = await DashboardController.ResolveYouTubeQuotaAsync(
            db,
            budget,
            Tenant,
            CancellationToken.None
        );

        remaining.Should().Be(8_400);
    }

    [Fact]
    public async Task YouTubeQuota_is_null_without_a_live_YouTube_connection()
    {
        ApiTestDbContext db = ApiTestDbContext.New();
        db.IntegrationConnections.Add(YouTubeConnection(AuthEnums.IntegrationStatus.Revoked));
        await db.SaveChangesAsync();
        IYouTubeQuotaBudget budget = Substitute.For<IYouTubeQuotaBudget>();
        budget.RemainingUnits.Returns(8_400);

        int? remaining = await DashboardController.ResolveYouTubeQuotaAsync(
            db,
            budget,
            Tenant,
            CancellationToken.None
        );

        remaining.Should().BeNull("a revoked connection is no connection; never a fake number");
    }

    // ─── youTubeSubscribers — a number only when YouTube really reports one ───

    [Fact]
    public async Task YouTubeSubscribers_reports_the_count_of_a_connected_channel()
    {
        IYouTubeChannelStatsService stats = Substitute.For<IYouTubeChannelStatsService>();
        stats
            .GetSubscriberCountAsync(Tenant, Arg.Any<CancellationToken>())
            .Returns(Result<int>.Success(1_234));

        int? subscribers = await DashboardController.ResolveYouTubeSubscribersAsync(
            stats,
            Tenant,
            CancellationToken.None
        );

        subscribers.Should().Be(1_234);
    }

    [Theory]
    [InlineData(YouTubeChannelStatsErrors.NotConnected)]
    [InlineData(YouTubeChannelStatsErrors.Hidden)]
    public async Task YouTubeSubscribers_is_null_when_YouTube_gives_no_number_never_zero(
        string code
    )
    {
        IYouTubeChannelStatsService stats = Substitute.For<IYouTubeChannelStatsService>();
        stats
            .GetSubscriberCountAsync(Tenant, Arg.Any<CancellationToken>())
            .Returns(Result<int>.Failure("no", code));

        int? subscribers = await DashboardController.ResolveYouTubeSubscribersAsync(
            stats,
            Tenant,
            CancellationToken.None
        );

        subscribers.Should().BeNull("a missing count is not a zero count");
    }

    [Fact]
    public async Task PlatformsLive_for_an_unknown_tenant_is_empty_not_a_throw()
    {
        ApiTestDbContext db = ApiTestDbContext.New();

        List<string> live = await DashboardController.ResolvePlatformsLiveAsync(
            db,
            Guid.NewGuid(),
            CancellationToken.None
        );

        live.Should().BeEmpty();
    }
}
