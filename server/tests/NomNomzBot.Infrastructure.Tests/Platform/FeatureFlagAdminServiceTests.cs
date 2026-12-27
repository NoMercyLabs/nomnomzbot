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
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Abstractions.Platform;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Platform;

/// <summary>
/// Proves the feature-flag admin writes (rollout-updates §5): SetFlag creates then updates a flag by key; SetOverride
/// upserts a per-tenant override, invalidates that channel's cached evaluation, and emits the changed + audit events;
/// writes against an unknown flag fail NOT_FOUND.
/// </summary>
public sealed class FeatureFlagAdminServiceTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-000000008001");
    private static readonly DateTimeOffset Now = new(2026, 6, 22, 12, 0, 0, TimeSpan.Zero);

    private static (
        FeatureFlagAdminService Sut,
        AuthDbContext Db,
        ICacheService Cache,
        RecordingEventBus Bus
    ) Build()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        ICacheService cache = Substitute.For<ICacheService>();
        RecordingEventBus bus = new();
        IBillingTierService tiers = Substitute.For<IBillingTierService>();
        return (new(db, bus, cache, tiers, new FakeTimeProvider(Now)), db, cache, bus);
    }

    private static async Task SeedFlagAsync(
        AuthDbContext db,
        string key = "feat",
        int rollout = 100
    )
    {
        db.FeatureFlags.Add(
            new()
            {
                Key = key,
                RolloutPercentage = rollout,
                CreatedAt = Now.UtcDateTime,
                UpdatedAt = Now.UtcDateTime,
            }
        );
        await db.SaveChangesAsync();
    }

    private static async Task SeedChannelAsync(AuthDbContext db, Guid id, string name)
    {
        db.Channels.Add(
            new Channel
            {
                Id = id,
                OwnerUserId = Guid.NewGuid(),
                Provider = AuthEnums.Platform.Twitch,
                ExternalChannelId = name + "-ext",
                Name = name,
                NameNormalized = name,
                Status = AuthEnums.ChannelStatus.Active,
            }
        );
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task SetFlag_creates_then_updates_by_key()
    {
        (FeatureFlagAdminService sut, AuthDbContext db, _, _) = Build();

        await sut.SetFlagAsync(new("feat", "desc", true, 50), null);
        await sut.SetFlagAsync(new("feat", "desc", true, 100), null);

        db.FeatureFlags.Single().RolloutPercentage.Should().Be(100);
    }

    [Fact]
    public async Task SetOverride_upserts_invalidates_cache_and_emits_events()
    {
        (
            FeatureFlagAdminService sut,
            AuthDbContext db,
            ICacheService cache,
            RecordingEventBus bus
        ) = Build();
        await SeedFlagAsync(db);
        await SeedChannelAsync(db, Channel, "stoney");

        Result<FeatureFlagOverrideDto> result = await sut.SetOverrideAsync(
            "feat",
            Channel,
            new(IsEnabled: true),
            null
        );

        result.IsSuccess.Should().BeTrue();
        result
            .Value.Should()
            .Be(
                new FeatureFlagOverrideDto(
                    "feat",
                    Channel,
                    "stoney",
                    true,
                    null,
                    null,
                    Now.UtcDateTime
                ),
                "the console shows the override read back, by channel name"
            );
        db.FeatureFlagOverrides.Single().IsEnabled.Should().BeTrue();
        await cache.Received().RemoveAsync($"ff:feat:{Channel}", Arg.Any<CancellationToken>());
        bus.Published.OfType<FeatureFlagChangedEvent>()
            .Should()
            .ContainSingle(e => e.FlagKey == "feat");
        bus.Published.OfType<FeatureFlagAdministeredEvent>().Should().ContainSingle();
    }

    [Fact]
    public async Task SetOverride_on_an_unknown_flag_is_not_found()
    {
        (FeatureFlagAdminService sut, _, _, _) = Build();

        Result<FeatureFlagOverrideDto> result = await sut.SetOverrideAsync(
            "missing",
            Channel,
            new(IsEnabled: true),
            null
        );

        result.ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task SetOverride_on_an_unknown_channel_is_refused_and_stores_nothing()
    {
        (FeatureFlagAdminService sut, AuthDbContext db, _, RecordingEventBus bus) = Build();
        await SeedFlagAsync(db);

        Result<FeatureFlagOverrideDto> result = await sut.SetOverrideAsync(
            "feat",
            Channel,
            new(IsEnabled: true),
            null
        );

        result.ErrorCode.Should().Be("NOT_FOUND");
        db.FeatureFlagOverrides.Should().BeEmpty("a mistyped id never becomes a phantom override");
        db.IamAuditLogs.Should().BeEmpty();
        bus.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task ListOverrides_reads_back_every_override_by_flag_then_channel_name()
    {
        (FeatureFlagAdminService sut, AuthDbContext db, _, _) = Build();
        await SeedFlagAsync(db, "beta:editor");
        await SeedFlagAsync(db, "alpha:widgets");
        Guid zed = Guid.Parse("0192a000-0000-7000-8000-0000000092aa");
        Guid amy = Guid.Parse("0192a000-0000-7000-8000-0000000092bb");
        await SeedChannelAsync(db, zed, "zed");
        await SeedChannelAsync(db, amy, "amy");
        await sut.SetOverrideAsync("beta:editor", zed, new(true, "beta tester"), null);
        await sut.SetOverrideAsync("beta:editor", amy, new(false), null);
        await sut.SetOverrideAsync("alpha:widgets", zed, new(true), null);

        IReadOnlyList<FeatureFlagOverrideDto> overrides = (await sut.ListOverridesAsync()).Value;

        overrides
            .Select(o => (o.FlagKey, o.ChannelName, o.IsEnabled))
            .Should()
            .Equal(
                ("alpha:widgets", "zed", true),
                ("beta:editor", "amy", false),
                ("beta:editor", "zed", true)
            );
        overrides.Single(o => o.Reason != null).Reason.Should().Be("beta tester");
        await sut.RemoveOverrideAsync("beta:editor", amy, null);
        (await sut.ListOverridesAsync())
            .Value.Should()
            .HaveCount(2, "a cleared override leaves the list");
    }

    [Fact]
    public async Task RemoveOverride_removes_and_invalidates()
    {
        (FeatureFlagAdminService sut, AuthDbContext db, ICacheService cache, _) = Build();
        await SeedFlagAsync(db);
        await SeedChannelAsync(db, Channel, "stoney");
        await sut.SetOverrideAsync("feat", Channel, new(true), null);

        Result result = await sut.RemoveOverrideAsync("feat", Channel, null);

        result.IsSuccess.Should().BeTrue();
        db.FeatureFlagOverrides.Should().BeEmpty();
        await cache.Received(2).RemoveAsync($"ff:feat:{Channel}", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SetFlag_writes_an_audit_row_naming_the_actor_flag_old_and_new_value()
    {
        (FeatureFlagAdminService sut, AuthDbContext db, _, _) = Build();
        Guid actor = Guid.Parse("0192a000-0000-7000-8000-0000000090aa");

        await sut.SetFlagAsync(new("feat", "desc", false, 0), actor);
        await sut.SetFlagAsync(new("feat", "desc", true, 100), actor);

        db.IamAuditLogs.Should().HaveCount(2);
        IamAuditLog second = db.IamAuditLogs.OrderBy(a => a.Id).Last();
        second.TargetResource.Should().Be("feat");
        second.Justification.Should().Contain(actor.ToString());
        second.Justification.Should().Contain("enabled=False");
        second.Justification.Should().Contain("enabled=True");
    }

    [Fact]
    public async Task SetOverride_and_RemoveOverride_each_write_an_audit_row()
    {
        (FeatureFlagAdminService sut, AuthDbContext db, _, _) = Build();
        await SeedFlagAsync(db);
        await SeedChannelAsync(db, Channel, "stoney");
        Guid actor = Guid.Parse("0192a000-0000-7000-8000-0000000090bb");

        await sut.SetOverrideAsync("feat", Channel, new(true), actor);
        await sut.RemoveOverrideAsync("feat", Channel, actor);

        db.IamAuditLogs.Should().HaveCount(2);
        db.IamAuditLogs.Should()
            .Contain(a => a.Justification != null && a.Justification.Contains("new=(removed)"));
    }

    [Fact]
    public async Task PreviewGlobalToggle_counts_active_channels_with_no_override()
    {
        (FeatureFlagAdminService sut, AuthDbContext db, _, _) = Build();
        await SeedFlagAsync(db, "integration:spotify");
        Guid overriddenTenant = Guid.Parse("0192a000-0000-7000-8000-0000000091aa");
        Guid affectedTenant = Guid.Parse("0192a000-0000-7000-8000-0000000091bb");
        Guid suspendedTenant = Guid.Parse("0192a000-0000-7000-8000-0000000091cc");
        db.Channels.AddRange(
            new Channel
            {
                Id = overriddenTenant,
                OwnerUserId = Guid.NewGuid(),
                Provider = AuthEnums.Platform.Twitch,
                ExternalChannelId = "overridden-ext",
                Name = "overridden",
                NameNormalized = "overridden",
                Status = AuthEnums.ChannelStatus.Active,
            },
            new Channel
            {
                Id = affectedTenant,
                OwnerUserId = Guid.NewGuid(),
                Provider = AuthEnums.Platform.Twitch,
                ExternalChannelId = "affected-ext",
                Name = "affected",
                NameNormalized = "affected",
                Status = AuthEnums.ChannelStatus.Active,
            },
            new Channel
            {
                Id = suspendedTenant,
                OwnerUserId = Guid.NewGuid(),
                Provider = AuthEnums.Platform.Twitch,
                ExternalChannelId = "suspended-ext",
                Name = "suspended",
                NameNormalized = "suspended",
                Status = AuthEnums.ChannelStatus.Suspended,
            }
        );
        await db.SaveChangesAsync();
        await sut.SetOverrideAsync("integration:spotify", overriddenTenant, new(false), null);

        Result<FeatureFlagBlastRadiusDto> result = await sut.PreviewGlobalToggleAsync(
            "integration:spotify"
        );

        result.IsSuccess.Should().BeTrue();
        // The overridden tenant is insulated from the global toggle either way, and the suspended tenant is
        // not an active channel — only the un-overridden active channel actually feels a global flip.
        result.Value.TenantsAffected.Should().Be(1);
        result.Value.SampleChannelNames.Should().ContainSingle().Which.Should().Be("affected");
    }

    [Fact]
    public async Task PreviewGlobalToggle_counts_nobody_at_zero_rollout_and_everybody_when_the_change_raises_it()
    {
        (FeatureFlagAdminService sut, AuthDbContext db, _, _) = Build();
        await SeedFlagAsync(db, rollout: 0);
        await SeedChannelAsync(db, Channel, "first");
        await SeedChannelAsync(db, Guid.NewGuid(), "second");

        FeatureFlagBlastRadiusDto flipped = (await sut.PreviewGlobalToggleAsync("feat")).Value;
        FeatureFlagBlastRadiusDto raised = (
            await sut.PreviewGlobalToggleAsync("feat", new("feat", null, true, 100))
        ).Value;

        flipped.TenantsAffected.Should().Be(0);
        raised.TenantsAffected.Should().Be(2);
        raised.SampleChannelNames.Should().Equal("first", "second");
    }

    [Fact]
    public async Task SetFlag_refuses_a_consent_nobody_can_give_and_stores_nothing()
    {
        (FeatureFlagAdminService sut, AuthDbContext db, _, _) = Build();

        Result<FeatureFlagDto> result = await sut.SetFlagAsync(
            new("feat", null, true, 100, RequiresConsent: "tracking"),
            null
        );

        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        db.FeatureFlags.Should().BeEmpty();
    }

    [Fact]
    public async Task PreviewGlobalToggle_on_an_unknown_flag_is_not_found()
    {
        (FeatureFlagAdminService sut, _, _, _) = Build();

        Result<FeatureFlagBlastRadiusDto> result = await sut.PreviewGlobalToggleAsync("missing");

        result.ErrorCode.Should().Be("NOT_FOUND");
    }
}
