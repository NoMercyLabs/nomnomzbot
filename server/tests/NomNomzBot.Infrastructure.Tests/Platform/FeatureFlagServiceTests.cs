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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Platform;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Platform;

/// <summary>
/// Proves feature-flag evaluation (platform-conventions §3.4 / rollout-updates §5): the global toggle, the
/// deterministic rollout-% bucket (0% off, 100% on), an unexpired tenant override winning over the global state,
/// an expired override being ignored, and an unknown flag failing closed.
/// </summary>
public sealed class FeatureFlagServiceTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-000000007001");
    private static readonly DateTimeOffset Now = new(2026, 6, 22, 12, 0, 0, TimeSpan.Zero);

    private static (FeatureFlagService Sut, AuthDbContext Db) Build(bool tierMet = true)
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        ICurrentTenantService tenant = Substitute.For<ICurrentTenantService>();
        IFeatureFlagCacheService cache = Substitute.For<IFeatureFlagCacheService>();
        cache
            .GetAsync(Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new FeatureFlagCacheRead(null, string.Empty)); // always a cache miss so evaluation runs
        IBillingTierService tiers = Substitute.For<IBillingTierService>();
        tiers
            .IsTierAtLeastAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(tierMet));
        return (new(db, tenant, cache, tiers, new FakeTimeProvider(Now)), db);
    }

    [Theory]
    [InlineData(null, null, false)]
    [InlineData("granted", null, true)]
    [InlineData("granted", "withdrawn", false)]
    [InlineData("withdrawn", "granted", true)]
    public async Task A_flag_with_a_consent_follows_the_owners_answer_and_the_channel_answer_wins(
        string? platformAnswer,
        string? channelAnswer,
        bool expected
    )
    {
        (FeatureFlagService sut, AuthDbContext db) = Build();
        Guid owner = Guid.Parse("0192a000-0000-7000-8000-0000000070aa");
        FeatureFlag flag = await SeedFlagAsync(db, global: true, rollout: 100);
        flag.RequiresConsent = ConsentTypes.Age18Gambling;
        db.Channels.Add(
            new()
            {
                Id = Channel,
                OwnerUserId = owner,
                Provider = AuthEnums.Platform.Twitch,
                ExternalChannelId = "owner-ext",
                Name = "owner",
                NameNormalized = "owner",
                Status = AuthEnums.ChannelStatus.Active,
            }
        );
        AddAnswer(db, owner, null, platformAnswer);
        AddAnswer(db, owner, Channel, channelAnswer);
        // A viewer's consent on this channel is not the owner's.
        AddAnswer(db, Guid.NewGuid(), Channel, "granted");
        await db.SaveChangesAsync();

        (await sut.IsEnabledForAsync("feat", Channel)).Should().Be(expected);
    }

    private static void AddAnswer(
        AuthDbContext db,
        Guid subject,
        Guid? broadcasterId,
        string? status
    )
    {
        if (status is null)
            return;

        db.ConsentRecords.Add(
            new()
            {
                BroadcasterId = broadcasterId,
                SubjectUserId = subject,
                SubjectIdHash = subject.ToString("N"),
                ConsentType = ConsentTypes.Age18Gambling,
                Status = status,
                LawfulBasis = "consent",
                GrantedAt = Now.UtcDateTime,
                WithdrawnAt = status == "withdrawn" ? Now.UtcDateTime : null,
            }
        );
    }

    private static async Task<FeatureFlag> SeedFlagAsync(
        AuthDbContext db,
        bool global,
        int rollout,
        string key = "feat"
    )
    {
        FeatureFlag flag = new()
        {
            Key = key,
            IsEnabledGlobally = global,
            RolloutPercentage = rollout,
            CreatedAt = Now.UtcDateTime,
            UpdatedAt = Now.UtcDateTime,
        };
        db.FeatureFlags.Add(flag);
        await db.SaveChangesAsync();
        return flag;
    }

    [Fact]
    public async Task Enabled_when_global_on_at_full_rollout()
    {
        (FeatureFlagService sut, AuthDbContext db) = Build();
        await SeedFlagAsync(db, global: true, rollout: 100);

        (await sut.IsEnabledForAsync("feat", Channel)).Should().BeTrue();
    }

    [Fact]
    public async Task Disabled_when_global_off()
    {
        (FeatureFlagService sut, AuthDbContext db) = Build();
        await SeedFlagAsync(db, global: false, rollout: 100);

        (await sut.IsEnabledForAsync("feat", Channel)).Should().BeFalse();
    }

    [Fact]
    public async Task Disabled_at_zero_percent_rollout()
    {
        (FeatureFlagService sut, AuthDbContext db) = Build();
        await SeedFlagAsync(db, global: true, rollout: 0);

        (await sut.IsEnabledForAsync("feat", Channel)).Should().BeFalse();
    }

    [Fact]
    public async Task An_unexpired_override_wins_over_global_off()
    {
        (FeatureFlagService sut, AuthDbContext db) = Build();
        FeatureFlag flag = await SeedFlagAsync(db, global: false, rollout: 0);
        db.FeatureFlagOverrides.Add(
            new()
            {
                FeatureFlagId = flag.Id,
                BroadcasterId = Channel,
                IsEnabled = true,
                CreatedAt = Now.UtcDateTime,
                UpdatedAt = Now.UtcDateTime,
            }
        );
        await db.SaveChangesAsync();

        (await sut.IsEnabledForAsync("feat", Channel)).Should().BeTrue();
    }

    [Fact]
    public async Task An_expired_override_is_ignored()
    {
        (FeatureFlagService sut, AuthDbContext db) = Build();
        FeatureFlag flag = await SeedFlagAsync(db, global: false, rollout: 0);
        db.FeatureFlagOverrides.Add(
            new()
            {
                FeatureFlagId = flag.Id,
                BroadcasterId = Channel,
                IsEnabled = true,
                ExpiresAt = Now.UtcDateTime.AddHours(-1),
                CreatedAt = Now.UtcDateTime,
                UpdatedAt = Now.UtcDateTime,
            }
        );
        await db.SaveChangesAsync();

        (await sut.IsEnabledForAsync("feat", Channel)).Should().BeFalse();
    }

    [Fact]
    public async Task An_unknown_flag_fails_closed()
    {
        (FeatureFlagService sut, _) = Build();

        (await sut.IsEnabledForAsync("nope", Channel)).Should().BeFalse();
    }

    [Fact]
    public async Task Disabled_when_below_the_minimum_tier()
    {
        (FeatureFlagService sut, AuthDbContext db) = Build(tierMet: false);
        FeatureFlag flag = await SeedFlagAsync(db, global: true, rollout: 100);
        flag.MinTierKey = "pro";
        await db.SaveChangesAsync();

        (await sut.IsEnabledForAsync("feat", Channel)).Should().BeFalse();
    }

    [Fact]
    public async Task A_tenant_lands_on_the_same_side_of_a_partial_rollout_every_time()
    {
        (FeatureFlagService sut, AuthDbContext db) = Build();
        await SeedFlagAsync(db, global: true, rollout: 30);

        bool first = await sut.IsEnabledForAsync("feat", Channel);
        bool second = await sut.IsEnabledForAsync("feat", Channel);
        bool third = await sut.IsEnabledForAsync("feat", Channel);

        second.Should().Be(first);
        third.Should().Be(first);
    }

    [Fact]
    public async Task A_partial_rollout_admits_roughly_its_percentage_of_a_large_tenant_set()
    {
        (FeatureFlagService sut, AuthDbContext db) = Build();
        await SeedFlagAsync(db, global: true, rollout: 30);

        const int tenantCount = 5000;
        int admitted = 0;
        for (int i = 0; i < tenantCount; i++)
        {
            Guid tenant = Guid.NewGuid();
            bool enabled = await sut.IsEnabledForAsync("feat", tenant);
            bool enabledAgain = await sut.IsEnabledForAsync("feat", tenant);
            // Same tenant, same side, every time — a percentage nothing evaluates could never keep this promise.
            enabledAgain.Should().Be(enabled);
            if (enabled)
                admitted++;
        }

        double share = admitted / (double)tenantCount;
        share
            .Should()
            .BeInRange(
                0.25,
                0.35,
                "a stable FNV-1a bucket over a large random tenant set should land close to the configured 30% ramp"
            );
    }
}
