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
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Billing;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Content.Billing;
using NomNomzBot.Infrastructure.Platform.Templating;
using NomNomzBot.Infrastructure.Tests.Commands;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Supporters;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Billing;

/// <summary>
/// Proves the seeded tier limits are ENFORCED, not decorative (monetization-billing.md §3.3): an at-cap
/// create is refused with <c>QUOTA_EXCEEDED</c> and persists nothing; the per-trigger variation cap guards
/// create AND update; event_responses carries NO cap at all (S-EVENTRESPONSE-NO-CREATE — a fixed, seeded
/// catalogue can never be user-created past any limit); and the unlimited (-1, self-host) shape gates
/// nothing.
/// </summary>
public sealed class TierQuotaEnforcementTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000ee01");

    // ─── custom_commands + response variations ──────────────────────────────

    private static CommandService Commands(CommandsTestDbContext db, IResourceQuotaService quota) =>
        new(
            db,
            Substitute.For<IChannelRegistry>(),
            new RecordingEventBus(),
            quota,
            new TemplateHelperValidator(),
            new CommandBindingGuard([]),
            TestBinding.Allowed
        );

    [Fact]
    public async Task Command_create_at_the_cap_is_refused_and_persists_nothing()
    {
        CommandsTestDbContext db = CommandsTestDbContext.New();
        db.TenantLimitOverrides.Add(
            new()
            {
                BroadcasterId = Channel,
                LimitKey = "custom_commands",
                LimitValue = 2,
                Reason = "cap for the test",
                GrantedByPrincipalId = Guid.NewGuid(),
            }
        );
        await db.SaveChangesAsync();
        CommandService sut = Commands(
            db,
            new ResourceQuotaService(
                Substitute.For<IBillingTierService>(),
                Substitute.For<IUsageMeteringService>(),
                db,
                new FakeTimeProvider()
            )
        );

        (await sut.CreateAsync(Channel.ToString(), new() { Name = "one", TemplateResponse = "hi" }))
            .IsSuccess.Should()
            .BeTrue();
        (await sut.CreateAsync(Channel.ToString(), new() { Name = "two", TemplateResponse = "hi" }))
            .IsSuccess.Should()
            .BeTrue();

        Result<CommandDto> third = await sut.CreateAsync(
            Channel.ToString(),
            new() { Name = "three", TemplateResponse = "hi" }
        );

        third.ErrorCode.Should().Be("QUOTA_EXCEEDED");
        (await db.Commands.CountAsync(c => c.BroadcasterId == Channel)).Should().Be(2);
    }

    [Fact]
    public async Task Command_variation_list_over_the_cap_is_refused_on_create_and_update()
    {
        CommandsTestDbContext db = CommandsTestDbContext.New();
        db.TenantLimitOverrides.Add(
            new()
            {
                BroadcasterId = Channel,
                LimitKey = "response_variations_per_trigger",
                LimitValue = 2,
                Reason = "cap for the test",
                GrantedByPrincipalId = Guid.NewGuid(),
            }
        );
        await db.SaveChangesAsync();
        CommandService sut = Commands(
            db,
            new ResourceQuotaService(
                Substitute.For<IBillingTierService>(),
                Substitute.For<IUsageMeteringService>(),
                db,
                new FakeTimeProvider()
            )
        );

        Result<CommandDto> over = await sut.CreateAsync(
            Channel.ToString(),
            new()
            {
                Name = "multi",
                TemplateResponse = "hi",
                TemplateResponses = ["a", "b", "c"],
            }
        );
        over.ErrorCode.Should().Be("QUOTA_EXCEEDED");

        (
            await sut.CreateAsync(
                Channel.ToString(),
                new()
                {
                    Name = "multi",
                    TemplateResponse = "hi",
                    TemplateResponses = ["a", "b"],
                }
            )
        ).IsSuccess.Should().BeTrue();

        Result<CommandDto> updated = await sut.UpdateAsync(
            Channel.ToString(),
            "multi",
            new() { TemplateResponses = ["a", "b", "c"] }
        );
        updated.ErrorCode.Should().Be("QUOTA_EXCEEDED");
        (await db.Commands.SingleAsync(c => c.NameNormalized == "multi"))
            .TemplateResponses.Should()
            .HaveCount(2, "the refused update must not have written the oversized list");
    }

    // ─── timers ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Timer_create_at_the_cap_is_refused_and_persists_nothing()
    {
        CommandsTestDbContext db = CommandsTestDbContext.New();
        db.TenantLimitOverrides.Add(
            new()
            {
                BroadcasterId = Channel,
                LimitKey = "timers",
                LimitValue = 1,
                Reason = "cap for the test",
                GrantedByPrincipalId = Guid.NewGuid(),
            }
        );
        await db.SaveChangesAsync();
        TimerManagementService sut = new(
            db,
            new RecordingEventBus(),
            new ResourceQuotaService(
                Substitute.For<IBillingTierService>(),
                Substitute.For<IUsageMeteringService>(),
                db,
                new FakeTimeProvider()
            ),
            new TemplateHelperValidator(),
            TestBinding.Allowed
        );

        (await sut.CreateAsync(Channel.ToString(), new() { Name = "first", Messages = ["hi"] }))
            .IsSuccess.Should()
            .BeTrue();

        Result<TimerDto> second = await sut.CreateAsync(
            Channel.ToString(),
            new() { Name = "second", Messages = ["yo"] }
        );

        second.ErrorCode.Should().Be("QUOTA_EXCEEDED");
        (await db.Timers.CountAsync(t => t.BroadcasterId == Channel)).Should().Be(1);
    }

    // ─── event_responses (S-EVENTRESPONSE-NO-CREATE: no cap — rows are a fixed catalogue) ──────

    [Fact]
    public void Event_responses_is_not_a_declared_limited_resource()
    {
        // Rows are seeded per event type and never user-created, so a per-channel cap here could never
        // be reached — it would be a decorative, unenforceable number (removed from the registry).
        LimitedResourceRegistry
            .TryGet("event_responses", out _)
            .Should()
            .BeFalse(
                "event_responses carries no limit — the catalogue is fixed-size, never user-created"
            );
    }

    [Fact]
    public async Task Enabling_every_seeded_event_response_is_never_blocked_by_a_quota()
    {
        SupporterTestDbContext db = SupporterTestDbContext.New();
        EventResponseService sut = new(
            db,
            new RecordingEventBus(),
            new TemplateHelperValidator(),
            TestBinding.Allowed
        );

        // Enabling many more rows than the old NEAR_FREE baseline never existed for this resource would
        // gate — there is no quota seam in EventResponseService for event_responses any more.
        foreach (string eventType in new[] { "channel.follow", "channel.raid", "channel.cheer" })
        {
            Result<EventResponseDto> upsert = await sut.UpsertAsync(
                Channel.ToString(),
                eventType,
                new() { IsEnabled = true, Message = "hi" }
            );
            upsert.IsSuccess.Should().BeTrue();
        }

        (await db.EventResponses.CountAsync(e => e.BroadcasterId == Channel && e.IsEnabled))
            .Should()
            .Be(3);
    }

    // ─── unlimited (self-host) shape ─────────────────────────────────────────

    [Fact]
    public async Task Unlimited_tiers_gate_nothing()
    {
        CommandsTestDbContext db = CommandsTestDbContext.New();
        CommandService sut = Commands(db, TestQuota.Unlimited());

        for (int i = 0; i < 5; i++)
            (
                await sut.CreateAsync(
                    Channel.ToString(),
                    new()
                    {
                        Name = $"cmd{i}",
                        TemplateResponse = "hi",
                        TemplateResponses = ["a", "b", "c", "d"],
                    }
                )
            ).IsSuccess.Should().BeTrue();
    }

    // ─── seeder backfill ─────────────────────────────────────────────────────

    [Fact]
    public async Task Seeder_backfills_new_limit_keys_onto_existing_tiers_without_touching_values()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        // First seed run — the full catalogue lands, incl. sandbox_exec_ms.
        await new BillingTierSeeder(db).SeedAsync();
        await db.SaveChangesAsync();

        // Simulate an older deployment: drop one key and tune another's value.
        Domain.Billing.Entities.BillingTier baseTier = await db.BillingTiers.SingleAsync(t =>
            t.Key == "base"
        );
        Domain.Billing.Entities.TierLimit sandbox = await db.TierLimits.SingleAsync(l =>
            l.TierId == baseTier.Id && l.LimitKey == "sandbox_exec_ms"
        );
        db.TierLimits.Remove(sandbox);
        Domain.Billing.Entities.TierLimit tuned = await db.TierLimits.SingleAsync(l =>
            l.TierId == baseTier.Id && l.LimitKey == "tts_max_characters"
        );
        tuned.LimitValue = 12345; // operator-tuned — the seeder must never overwrite it
        await db.SaveChangesAsync();

        await new BillingTierSeeder(db).SeedAsync();
        await db.SaveChangesAsync();

        // The dropped key came back at its catalogue value; the tuned value survived.
        (
            await db.TierLimits.SingleAsync(l =>
                l.TierId == baseTier.Id && l.LimitKey == "sandbox_exec_ms"
            )
        )
            .LimitValue.Should()
            .Be(600_000);
        (
            await db.TierLimits.SingleAsync(l =>
                l.TierId == baseTier.Id && l.LimitKey == "tts_max_characters"
            )
        )
            .LimitValue.Should()
            .Be(12345);
    }
}
