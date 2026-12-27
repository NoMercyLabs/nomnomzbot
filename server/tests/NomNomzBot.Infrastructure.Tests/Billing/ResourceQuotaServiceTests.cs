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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.DTOs.Billing;
using NomNomzBot.Domain.Assets.Entities;
using NomNomzBot.Domain.Billing;
using NomNomzBot.Domain.Billing.Entities;
using NomNomzBot.Domain.Billing.Enums;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Sound.Entities;
using NomNomzBot.Infrastructure.Billing;
using NomNomzBot.Infrastructure.Content.Billing;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Billing;

/// <summary>
/// Proves the S-BUDGETS-a write-path seam (<see cref="ResourceQuotaService"/>): a NEAR_FREE resource is capped
/// at the registry's own safety baseline for EVERY tenant, self-host included — never tier-scaled, never a
/// paid ceiling — while a COST_DRIVING resource still resolves self-host to unlimited and a SaaS tenant to its
/// real tier limit, unchanged from <see cref="IBillingTierService"/>'s existing behavior.
/// </summary>
public sealed class ResourceQuotaServiceTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000000f9");

    private static (ResourceQuotaService Sut, AuthDbContext Db, FakeTimeProvider Clock) Build()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        BillingTierService tiers = new(db, TimeProvider.System, TestTiers.Unsubscribed());
        FakeTimeProvider clock = new();
        UsageMeteringService metering = new(
            db,
            tiers,
            new RecordingEventBus(),
            clock,
            TestConfiguration.Empty()
        );
        return (new(tiers, metering, db, clock), db, clock);
    }

    private static void SeedChannel(AuthDbContext db, string deploymentMode) =>
        db.Channels.Add(
            new()
            {
                Id = Channel,
                TwitchChannelId = "t1",
                Name = "chan",
                NameNormalized = "chan",
                DeploymentMode = deploymentMode,
            }
        );

    // ─── NEAR_FREE: uniform safety baseline, self-host included ────────────────

    [Fact]
    public async Task NearFree_resource_refuses_the_Nplus1th_row_on_self_host()
    {
        (ResourceQuotaService sut, AuthDbContext db, _) = Build();
        SeedChannel(db, AuthEnums.DeploymentMode.SelfHostFull);
        await db.SaveChangesAsync();

        // The registry's own custom_commands safety baseline (1500) — self-host is never crippled below it...
        QuotaCheckDto atBaseline = (await sut.CheckAsync(Channel, "custom_commands", 1500)).Value;
        atBaseline.Allowed.Should().BeTrue();

        // ...but self-host is ALSO never granted a commercial ceiling above it: the (N+1)th row is refused.
        QuotaCheckDto overBaseline = (await sut.CheckAsync(Channel, "custom_commands", 1501)).Value;
        overBaseline.Allowed.Should().BeFalse();
        overBaseline.Limit.Should().Be(1500);
    }

    [Fact]
    public async Task NearFree_resource_applies_the_same_baseline_to_a_saas_tenant_regardless_of_tier()
    {
        (ResourceQuotaService sut, AuthDbContext db, _) = Build();
        SeedChannel(db, AuthEnums.DeploymentMode.Saas);
        await new BillingTierSeeder(db).SeedAsync();
        await db.SaveChangesAsync();
        // Subscribe to the CHEAPEST tier, which seeds custom_commands=100 — a paid ceiling the near-free
        // seam must ignore entirely.
        BillingTier baseTier = await db.BillingTiers.FirstAsync(t => t.Key == "base");
        db.Subscriptions.Add(
            new()
            {
                BroadcasterId = Channel,
                TierId = baseTier.Id,
                Status = SubscriptionStatus.Active,
            }
        );
        await db.SaveChangesAsync();

        // 1200 exceeds the base tier's TierLimit (100) but is still under the registry's uniform safety
        // baseline (1500) — proving the near-free key is not gated by the tier's TierLimit row at all.
        QuotaCheckDto check = (await sut.CheckAsync(Channel, "custom_commands", 1200)).Value;

        check.Allowed.Should().BeTrue();
        check.Limit.Should().Be(1500);
    }

    // ─── COST_DRIVING: self-host unlimited, SaaS tier-scaled — unchanged ───────

    [Fact]
    public async Task CostDriving_resource_is_unlimited_on_self_host()
    {
        (ResourceQuotaService sut, AuthDbContext db, _) = Build();
        SeedChannel(db, AuthEnums.DeploymentMode.SelfHostFull);
        await db.SaveChangesAsync();

        QuotaCheckDto check = (await sut.CheckAsync(Channel, "tts_max_characters", 999_999)).Value;

        check.Allowed.Should().BeTrue();
        check.Limit.Should().Be(-1);
    }

    [Fact]
    public async Task CostDriving_resource_is_tier_scaled_on_saas()
    {
        (ResourceQuotaService sut, AuthDbContext db, _) = Build();
        SeedChannel(db, AuthEnums.DeploymentMode.Saas);
        await new BillingTierSeeder(db).SeedAsync();
        await db.SaveChangesAsync();
        BillingTier baseTier = await db.BillingTiers.FirstAsync(t => t.Key == "base");
        db.Subscriptions.Add(
            new()
            {
                BroadcasterId = Channel,
                TierId = baseTier.Id,
                Status = SubscriptionStatus.Active,
            }
        );
        await db.SaveChangesAsync();

        QuotaCheckDto underCap = (await sut.CheckAsync(Channel, "tts_max_characters", 500)).Value;
        QuotaCheckDto overCap = (await sut.CheckAsync(Channel, "tts_max_characters", 501)).Value;

        underCap.Allowed.Should().BeTrue();
        overCap.Allowed.Should().BeFalse();
        overCap.Limit.Should().Be(500); // base tier's seeded tts_max_characters
    }

    // ─── S-ADMIN-3: a per-tenant override wins over both baseline and tier ─────

    [Fact]
    public async Task TenantLimitOverride_raises_a_near_free_ceiling_above_the_uniform_safety_baseline()
    {
        (ResourceQuotaService sut, AuthDbContext db, _) = Build();
        SeedChannel(db, AuthEnums.DeploymentMode.SelfHostFull);
        db.TenantLimitOverrides.Add(
            new()
            {
                BroadcasterId = Channel,
                LimitKey = "custom_commands",
                LimitValue = 5000,
                Reason = "negotiated support exception",
                GrantedByPrincipalId = Guid.NewGuid(),
            }
        );
        await db.SaveChangesAsync();

        // 1501 exceeds the registry's uniform safety baseline (1500) and would normally be refused (proven by
        // NearFree_resource_refuses_the_Nplus1th_row_on_self_host above) — the override lifts it.
        QuotaCheckDto check = (await sut.CheckAsync(Channel, "custom_commands", 1501)).Value;

        check.Allowed.Should().BeTrue();
        check.Limit.Should().Be(5000);
    }

    [Fact]
    public async Task TenantLimitOverride_tightens_a_cost_driving_limit_below_the_tenants_tier()
    {
        (ResourceQuotaService sut, AuthDbContext db, _) = Build();
        SeedChannel(db, AuthEnums.DeploymentMode.Saas);
        await new BillingTierSeeder(db).SeedAsync();
        await db.SaveChangesAsync();
        BillingTier baseTier = await db.BillingTiers.FirstAsync(t => t.Key == "base");
        db.Subscriptions.Add(
            new()
            {
                BroadcasterId = Channel,
                TierId = baseTier.Id,
                Status = SubscriptionStatus.Active,
            }
        );
        db.TenantLimitOverrides.Add(
            new()
            {
                BroadcasterId = Channel,
                LimitKey = "tts_max_characters",
                LimitValue = 50,
                Reason = "abuse-response tightening",
                GrantedByPrincipalId = Guid.NewGuid(),
            }
        );
        await db.SaveChangesAsync();

        // The base tier alone would allow up to 500 (proven by CostDriving_resource_is_tier_scaled_on_saas) —
        // the override tightens it to 50 for this tenant only.
        QuotaCheckDto underOverride = (
            await sut.CheckAsync(Channel, "tts_max_characters", 50)
        ).Value;
        QuotaCheckDto overOverride = (
            await sut.CheckAsync(Channel, "tts_max_characters", 51)
        ).Value;

        underOverride.Allowed.Should().BeTrue();
        overOverride.Allowed.Should().BeFalse();
        overOverride.Limit.Should().Be(50);
    }

    [Fact]
    public async Task TenantLimitOverride_stops_applying_once_expired()
    {
        (ResourceQuotaService sut, AuthDbContext db, FakeTimeProvider clock) = Build();
        SeedChannel(db, AuthEnums.DeploymentMode.SelfHostFull);
        db.TenantLimitOverrides.Add(
            new()
            {
                BroadcasterId = Channel,
                LimitKey = "custom_commands",
                LimitValue = 5000,
                Reason = "temporary exception",
                GrantedByPrincipalId = Guid.NewGuid(),
                ExpiresAt = clock.GetUtcNow().UtcDateTime.AddHours(1),
            }
        );
        await db.SaveChangesAsync();

        QuotaCheckDto whileOpen = (await sut.CheckAsync(Channel, "custom_commands", 1501)).Value;
        whileOpen.Allowed.Should().BeTrue();
        whileOpen.Limit.Should().Be(5000);

        clock.Advance(TimeSpan.FromHours(2));

        // Past ExpiresAt the override no longer applies — resolution falls back to the registry's uniform
        // safety baseline (1500), refusing the same 1501st row again.
        QuotaCheckDto afterExpiry = (await sut.CheckAsync(Channel, "custom_commands", 1501)).Value;
        afterExpiry.Allowed.Should().BeFalse();
        afterExpiry.Limit.Should().Be(1500);
    }

    [Fact]
    public async Task The_usage_report_shows_the_overridden_limit_the_check_enforces()
    {
        (ResourceQuotaService sut, AuthDbContext db, _) = Build();
        SeedChannel(db, AuthEnums.DeploymentMode.Saas);
        await new BillingTierSeeder(db).SeedAsync();
        db.TenantLimitOverrides.Add(
            new()
            {
                BroadcasterId = Channel,
                LimitKey = "custom_commands",
                LimitValue = 5000,
                Reason = "negotiated support exception",
                GrantedByPrincipalId = Guid.NewGuid(),
            }
        );
        db.TenantLimitOverrides.Add(
            new()
            {
                BroadcasterId = Channel,
                LimitKey = "sandbox_exec_ms",
                LimitValue = 1000,
                Reason = "abuse-response tightening",
                GrantedByPrincipalId = Guid.NewGuid(),
            }
        );
        await db.SaveChangesAsync();

        IReadOnlyList<ResourceUsageDto> report = (await sut.GetUsageReportAsync(Channel)).Value;

        ResourceUsageDto commands = report.Single(r => r.LimitKey == "custom_commands");
        commands.Limit.Should().Be(5000);
        commands.SafetyBaseline.Should().Be(1500);
        report.Single(r => r.LimitKey == "sandbox_exec_ms").Limit.Should().Be(1000);
        (await sut.CheckAsync(Channel, "custom_commands", 5000)).Value.Limit.Should().Be(5000);
    }

    // ─── truthful usage: unknown key refuses loud, never silently allows ───────

    [Fact]
    public async Task An_undeclared_limit_key_fails_rather_than_silently_allowing()
    {
        (ResourceQuotaService sut, AuthDbContext db, _) = Build();
        SeedChannel(db, AuthEnums.DeploymentMode.SelfHostFull);
        await db.SaveChangesAsync();

        Application.Common.Models.Result<QuotaCheckDto> result = await sut.CheckAsync(
            Channel,
            "not_a_declared_resource",
            1
        );

        result.IsFailure.Should().BeTrue();
    }

    // ─── S-BUDGETS-b1: the usage report shares ONE count with enforcement ─────

    private static void SeedCommands(AuthDbContext db, Guid broadcasterId, int count)
    {
        for (int i = 0; i < count; i++)
            db.Commands.Add(
                new()
                {
                    BroadcasterId = broadcasterId,
                    Name = $"cmd{i}",
                    NameNormalized = $"cmd{i}",
                    TemplateResponse = "hi",
                }
            );
    }

    [Fact]
    public async Task GetCurrentCountAsync_matches_the_count_a_write_would_see_at_the_cap()
    {
        (ResourceQuotaService sut, AuthDbContext db, _) = Build();
        SeedChannel(db, AuthEnums.DeploymentMode.SelfHostFull);
        // Seed exactly the registry's custom_commands safety baseline (1500).
        SeedCommands(db, Channel, 1500);
        await db.SaveChangesAsync();

        // The read-side count (what the usage report would show)...
        long currentCount = (await sut.GetCurrentCountAsync(Channel, "custom_commands")).Value;
        currentCount.Should().Be(1500);

        // ...is the EXACT count the write path passes into CheckAsync. Proving the two never disagree: the
        // (N+1)th create — evaluated the same way CommandService does — is refused at this same count.
        QuotaCheckDto nextCreate = (
            await sut.CheckAsync(Channel, "custom_commands", currentCount + 1)
        ).Value;
        nextCreate.Allowed.Should().BeFalse();
        nextCreate.Limit.Should().Be(1500);

        // And the report for the resource under evaluation is built from that same GetCurrentCountAsync call —
        // never a second, independently-written counting query.
        ResourceUsageDto report = (await sut.GetUsageReportAsync(Channel)).Value.Single(r =>
            r.LimitKey == "custom_commands"
        );
        report.CurrentCount.Should().Be(currentCount);
        report.Limit.Should().Be(1500);
        report.Class.Should().Be(ResourceClass.NearFree);
    }

    [Fact]
    public async Task The_usage_report_shows_the_trigger_with_the_most_variations()
    {
        (ResourceQuotaService sut, AuthDbContext db, _) = Build();
        SeedChannel(db, AuthEnums.DeploymentMode.SelfHostFull);
        SeedCommands(db, Channel, 1);
        db.Commands.Add(
            new()
            {
                BroadcasterId = Channel,
                Name = "many",
                NameNormalized = "many",
                TemplateResponses = ["a", "b", "c"],
            }
        );
        await db.SaveChangesAsync();

        ResourceUsageDto variations = (await sut.GetUsageReportAsync(Channel)).Value.Single(r =>
            r.LimitKey == "response_variations_per_trigger"
        );

        variations.CurrentCount.Should().Be(3);
        variations.Limit.Should().Be(100);
    }

    [Fact]
    public async Task GetUsageReportAsync_never_leaks_another_tenants_rows_into_the_count()
    {
        (ResourceQuotaService sut, AuthDbContext db, _) = Build();
        Guid channelA = Channel;
        Guid channelB = Guid.Parse("0192a000-0000-7000-8000-0000000000fa");
        SeedChannel(db, AuthEnums.DeploymentMode.SelfHostFull);
        db.Channels.Add(
            new()
            {
                Id = channelB,
                TwitchChannelId = "t2",
                Name = "chan2",
                NameNormalized = "chan2",
                DeploymentMode = AuthEnums.DeploymentMode.SelfHostFull,
            }
        );
        SeedCommands(db, channelA, 3);
        SeedCommands(db, channelB, 7);
        await db.SaveChangesAsync();

        long countA = (await sut.GetCurrentCountAsync(channelA, "custom_commands")).Value;
        long countB = (await sut.GetCurrentCountAsync(channelB, "custom_commands")).Value;

        countA.Should().Be(3);
        countB.Should().Be(7);
    }

    [Fact]
    public async Task Self_host_usage_report_never_carries_a_commercial_ceiling_for_near_free_resources()
    {
        (ResourceQuotaService sut, AuthDbContext db, _) = Build();
        SeedChannel(db, AuthEnums.DeploymentMode.SelfHostFull);
        await db.SaveChangesAsync();

        IReadOnlyList<ResourceUsageDto> report = (await sut.GetUsageReportAsync(Channel)).Value;

        ResourceUsageDto customCommands = report.Single(r => r.LimitKey == "custom_commands");
        customCommands.Class.Should().Be(ResourceClass.NearFree);
        // The safety baseline IS the limit — never a tier-scaled, sellable ceiling — on self-host too.
        customCommands.Limit.Should().Be(customCommands.SafetyBaseline);

        ResourceUsageDto tts = report.Single(r => r.LimitKey == "tts_max_characters");
        tts.Class.Should().Be(ResourceClass.CostDriving);
        // -1 = unlimited: self-host reports no paid ceiling at all for the cost-driving resource either.
        tts.Limit.Should().Be(-1);
    }

    // ─── S-BUDGETS-b5: stored bytes are a live gauge, not an event-accumulated counter ─────

    [Fact]
    public async Task Sound_clip_storage_bytes_reads_the_real_sum_of_live_clip_sizes()
    {
        (ResourceQuotaService sut, AuthDbContext db, _) = Build();
        SeedChannel(db, AuthEnums.DeploymentMode.SelfHostFull);
        db.SoundClips.Add(
            new SoundClip
            {
                Id = Guid.NewGuid(),
                BroadcasterId = Channel,
                Name = "airhorn",
                DisplayName = "Airhorn",
                StorageKey = "clips/airhorn.mp3",
                MimeType = "audio/mpeg",
                SizeBytes = 3_000_000,
                CreatedByUserId = Guid.NewGuid(),
            }
        );
        db.SoundClips.Add(
            new SoundClip
            {
                Id = Guid.NewGuid(),
                BroadcasterId = Channel,
                Name = "boing",
                DisplayName = "Boing",
                StorageKey = "clips/boing.mp3",
                MimeType = "audio/mpeg",
                SizeBytes = 1_500_000,
                CreatedByUserId = Guid.NewGuid(),
            }
        );
        await db.SaveChangesAsync();

        long counted = (await sut.GetCurrentCountAsync(Channel, "sound_clip_storage_bytes")).Value;
        counted.Should().Be(4_500_000, "the meter must read real stored bytes, not an estimate");

        // Adding a third clip changes the live gauge on the next read — proving it is a fresh SUM query, not
        // a cached/estimated value.
        db.SoundClips.Add(
            new SoundClip
            {
                Id = Guid.NewGuid(),
                BroadcasterId = Channel,
                Name = "kazoo",
                DisplayName = "Kazoo",
                StorageKey = "clips/kazoo.mp3",
                MimeType = "audio/mpeg",
                SizeBytes = 500_000,
                CreatedByUserId = Guid.NewGuid(),
            }
        );
        await db.SaveChangesAsync();

        long afterAdd = (await sut.GetCurrentCountAsync(Channel, "sound_clip_storage_bytes")).Value;
        afterAdd.Should().Be(5_000_000);

        // The usage report reads through the SAME seam — never a second, independently-written query.
        ResourceUsageDto report = (await sut.GetUsageReportAsync(Channel)).Value.Single(r =>
            r.LimitKey == "sound_clip_storage_bytes"
        );
        report.CurrentCount.Should().Be(afterAdd);
        report.Class.Should().Be(ResourceClass.CostDriving);
        report.Limit.Should().Be(-1, "self-host is never charged a commercial storage ceiling");
    }

    [Fact]
    public async Task Channel_asset_storage_bytes_reads_the_real_sum_of_live_asset_sizes_and_is_tier_scaled_on_saas()
    {
        (ResourceQuotaService sut, AuthDbContext db, _) = Build();
        SeedChannel(db, AuthEnums.DeploymentMode.Saas);
        await new BillingTierSeeder(db).SeedAsync();
        await db.SaveChangesAsync();
        BillingTier baseTier = await db.BillingTiers.FirstAsync(t => t.Key == "base");
        db.Subscriptions.Add(
            new()
            {
                BroadcasterId = Channel,
                TierId = baseTier.Id,
                Status = SubscriptionStatus.Active,
            }
        );
        db.ChannelAssets.Add(
            new ChannelAsset
            {
                Id = Guid.NewGuid(),
                BroadcasterId = Channel,
                Name = "boot-chime",
                DisplayName = "Boot Chime",
                Kind = "audio",
                MimeType = "audio/wav",
                StorageKey = "assets/boot-chime.wav",
                SizeBytes = 2_048,
                CreatedByUserId = Guid.NewGuid(),
            }
        );
        await db.SaveChangesAsync();

        long counted = (
            await sut.GetCurrentCountAsync(Channel, "channel_asset_storage_bytes")
        ).Value;
        counted.Should().Be(2_048);

        ResourceUsageDto report = (await sut.GetUsageReportAsync(Channel)).Value.Single(r =>
            r.LimitKey == "channel_asset_storage_bytes"
        );
        report.CurrentCount.Should().Be(2_048);
        // Base tier's seeded 100 MB ceiling — a real, tier-scaled commercial limit, unlike self-host.
        report.Limit.Should().Be(100L * 1024 * 1024);
    }
}
