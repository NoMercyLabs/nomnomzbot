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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Giveaways.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Giveaways.Entities;
using NomNomzBot.Domain.Giveaways.Events;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Giveaways;
using NomNomzBot.Infrastructure.Giveaways.PipelineActions;
using NomNomzBot.Infrastructure.Tests.Economy;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Persistence;
using NSubstitute;
// Disambiguate from the Gate-2 ActionDefinition entity (Domain.Identity.Entities).
using ActionDefinition = NomNomzBot.Application.Abstractions.Pipeline.ActionDefinition;

namespace NomNomzBot.Infrastructure.Tests.Giveaways;

/// <summary>
/// Proves the giveaway campaign mechanics (giveaways.md §8): the single-active guard; entry dedupe, the
/// spend_giveaway cost debit (with the honest INSUFFICIENT_FUNDS propagation and NO orphan entry row),
/// eligibility rejections with reasons, and sub-luck ticket weighting; the draw appending exactly
/// WinnerCount distinct winner rows — never the broadcaster — publishing GiveawayDrawnEvent with the
/// right ids, running fulfillment per winner, and flagging code-pool exhaustion loudly; the re-roll
/// marking + replacing (never rewriting) while excluding every prior winner.
/// </summary>
public sealed class GiveawayServiceTests
{
    private static readonly Guid Tenant = Guid.Parse("0193a000-0000-7000-8000-0000000000a1");
    private static readonly Guid Owner = Guid.Parse("0193a000-0000-7000-8000-0000000000a9");

    private sealed record Harness(
        GiveawayService Service,
        AuthDbContext Db,
        ICurrencyAccountService Accounts,
        IGiveawayFulfillment Fulfillment,
        IEventBus Bus,
        IAgeConsentService AgeConsent
    );

    // Defaults to a passing age-consent gate so every test that doesn't care about D5 stays unaffected;
    // the value-out-gate tests override this per case.
    private static Harness Build(bool ageConsentGranted = true, ITwitchUsersApi? users = null)
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Channels.Add(
            new()
            {
                Id = Tenant,
                OwnerUserId = Owner,
                Provider = AuthEnums.Platform.Twitch,
                ExternalChannelId = "tw-1",
                TwitchChannelId = "tw-1",
                Name = "streamer",
                NameNormalized = "streamer",
                IsOnboarded = true,
                DeploymentMode = AuthEnums.DeploymentMode.Saas,
                BillingTierKey = "free",
            }
        );
        db.SaveChanges();

        ICurrencyAccountService accounts = Substitute
            .For<ICurrencyAccountService>()
            .RunningSteps<GiveawayEntry>();
        accounts
            .PostLedgerEntryAsync(
                Arg.Any<Guid>(),
                Arg.Any<PostLedgerEntryCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call => Result.Success(LedgerEntry(42)));

        IGiveawayFulfillment fulfillment = Substitute.For<IGiveawayFulfillment>();
        fulfillment
            .ReserveAsync(
                Arg.Any<Giveaway>(),
                Arg.Any<GiveawayWinner>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        IEventBus bus = Substitute.For<IEventBus>();
        IUnitOfWork unitOfWork = new PassThroughUnitOfWork();
        IAgeConsentService ageConsent = Substitute.For<IAgeConsentService>();
        ageConsent
            .HasGrantedAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(ageConsentGranted));

        GiveawayService service = new(
            db,
            unitOfWork,
            bus,
            accounts,
            fulfillment,
            ageConsent,
            TimeProvider.System,
            NullLogger<GiveawayService>.Instance,
            users
        );
        return new(service, db, accounts, fulfillment, bus, ageConsent);
    }

    private static CurrencyLedgerEntryDto LedgerEntry(long id) =>
        new(
            Id: id,
            TenantPosition: id,
            AccountId: Guid.NewGuid(),
            ViewerUserId: Guid.NewGuid(),
            Amount: -25,
            BalanceAfter: 975,
            EntryType: nameof(CurrencyEntryType.SpendGiveaway),
            SourceType: nameof(CurrencyLedgerSourceType.Giveaway),
            SourceId: null,
            RelatedEntryId: null,
            EventId: null,
            Reason: null,
            ActorUserId: null,
            CreatedAt: DateTime.UtcNow
        );

    private static Guid SeedViewer(
        AuthDbContext db,
        string twitchId,
        CommunityStanding? standing = null,
        string? subTier = null
    )
    {
        User viewer = new()
        {
            Id = Guid.CreateVersion7(),
            Username = $"viewer-{twitchId}",
            UsernameNormalized = $"viewer-{twitchId}",
            DisplayName = $"Viewer {twitchId}",
            TwitchUserId = twitchId,
        };
        db.Users.Add(viewer);
        if (standing is { } s)
            db.ChannelCommunityStandings.Add(
                new()
                {
                    BroadcasterId = Tenant,
                    UserId = viewer.Id,
                    Standing = s,
                    LevelValue = s switch
                    {
                        CommunityStanding.Subscriber => 2,
                        CommunityStanding.Vip => 4,
                        CommunityStanding.Artist => 6,
                        CommunityStanding.Moderator => 10,
                        _ => 0,
                    },
                    SubTier = subTier,
                }
            );
        db.SaveChanges();
        return viewer.Id;
    }

    private static async Task<Guid> SeedOpenGiveawayAsync(
        Harness harness,
        UpsertGiveawayRequest? request = null
    )
    {
        Result<GiveawayDto> created = await harness.Service.CreateAsync(
            Tenant,
            request
                ?? new UpsertGiveawayRequest(
                    "Test Drop",
                    GiveawayEntryMode.Keyword,
                    Keyword: "!win"
                ),
            CancellationToken.None
        );
        created.IsSuccess.Should().BeTrue(created.ErrorMessage);
        Result<GiveawayDto> opened = await harness.Service.OpenAsync(
            Tenant,
            created.Value.Id,
            CancellationToken.None
        );
        opened.IsSuccess.Should().BeTrue(opened.ErrorMessage);
        return created.Value.Id;
    }

    [Fact]
    public async Task Only_one_giveaway_can_be_active_per_channel()
    {
        Harness harness = Build();
        await SeedOpenGiveawayAsync(harness);

        Result<GiveawayDto> second = await harness.Service.CreateAsync(
            Tenant,
            new("Second", GiveawayEntryMode.Keyword, Keyword: "!two"),
            CancellationToken.None
        );
        Result<GiveawayDto> opened = await harness.Service.OpenAsync(
            Tenant,
            second.Value.Id,
            CancellationToken.None
        );

        opened.IsFailure.Should().BeTrue();
        opened.ErrorCode.Should().Be("GIVEAWAY_ALREADY_ACTIVE");
        opened.ErrorMessage.Should().Contain("draw or delete it first");
    }

    // The auto-close worker closes any open giveaway whose planned time has passed, so keeping the old time
    // would close a reopened one again within a tick.
    [Fact]
    public async Task Reopening_a_giveaway_drops_a_close_time_that_has_passed()
    {
        Harness harness = Build();
        Guid giveawayId = await SeedOpenGiveawayAsync(harness);
        await harness.Service.CloseAsync(Tenant, giveawayId, CancellationToken.None);
        Giveaway row = harness.Db.Giveaways.Single(g => g.Id == giveawayId);
        row.ScheduledCloseAt = DateTime.UtcNow.AddMinutes(-5);
        await harness.Db.SaveChangesAsync();

        Result<GiveawayDto> opened = await harness.Service.OpenAsync(
            Tenant,
            giveawayId,
            CancellationToken.None
        );

        opened.IsSuccess.Should().BeTrue(opened.ErrorMessage);
        opened.Value.ScheduledCloseAt.Should().BeNull();
    }

    // ─── Pipeline steps: close and redraw ─────────────────────────────────────────────────────

    private static PipelineExecutionContext StepContext(string messageId) =>
        new()
        {
            BroadcasterId = Tenant,
            TriggeredByUserId = "tw-1",
            TriggeredByDisplayName = "streamer",
            MessageId = messageId,
            RawMessage = "!step",
        };

    private static ActionDefinition Step(string type) => new() { Type = type, Parameters = [] };

    [Fact]
    public async Task Close_step_stops_new_entries()
    {
        Harness harness = Build();
        Guid early = SeedViewer(harness.Db, "111");
        Guid late = SeedViewer(harness.Db, "222");
        Guid id = await SeedOpenGiveawayAsync(harness);
        await harness.Service.EnterAsync(Tenant, id, early, CancellationToken.None);
        CloseGiveawayAction sut = new(harness.Service, harness.Db);

        ActionResult closed = await sut.ExecuteAsync(StepContext("m1"), Step("close_giveaway"));
        Result<GiveawayEntryDto> entered = await harness.Service.EnterAsync(
            Tenant,
            id,
            late,
            CancellationToken.None
        );

        closed.Succeeded.Should().BeTrue(closed.ErrorMessage);
        entered.ErrorCode.Should().Be("GIVEAWAY_NOT_OPEN");
        (await harness.Db.GiveawayEntries.Select(e => e.ViewerUserId).ToListAsync())
            .Should()
            .Equal(early);
    }

    [Fact]
    public async Task Redraw_step_never_picks_an_earlier_winner_and_runs_once_per_trigger()
    {
        Harness harness = Build();
        Guid one = SeedViewer(harness.Db, "111");
        Guid two = SeedViewer(harness.Db, "222");
        Guid id = await SeedOpenGiveawayAsync(harness);
        await harness.Service.EnterAsync(Tenant, id, one, CancellationToken.None);
        await harness.Service.EnterAsync(Tenant, id, two, CancellationToken.None);
        await harness.Service.CloseAsync(Tenant, id, CancellationToken.None);
        Result<IReadOnlyList<GiveawayWinnerDto>> drawn = await harness.Service.DrawAsync(
            Tenant,
            id,
            CancellationToken.None
        );
        Guid first = drawn.Value.Single().ViewerUserId;
        RedrawGiveawayAction sut = new(
            harness.Service,
            harness.Db,
            Substitute.For<IUserService>(),
            new MentionTargetResolver(harness.Db),
            TimeProvider.System
        );
        PipelineExecutionContext trigger = StepContext("m1");

        ActionResult redrawn = await sut.ExecuteAsync(trigger, Step("redraw_giveaway"));
        ActionResult repeated = await sut.ExecuteAsync(trigger, Step("redraw_giveaway"));
        // Both entrants have won now, so a later redraw has nobody left to pick.
        ActionResult exhausted = await sut.ExecuteAsync(StepContext("m2"), Step("redraw_giveaway"));

        redrawn.Succeeded.Should().BeTrue(redrawn.ErrorMessage);
        repeated.Succeeded.Should().BeFalse();
        exhausted.Succeeded.Should().BeFalse();
        List<GiveawayWinner> winners = await harness
            .Db.GiveawayWinners.AsNoTracking()
            .ToListAsync();
        winners.Should().HaveCount(2);
        winners
            .Single(w => w.Status == GiveawayWinnerStatus.Redrawn)
            .ViewerUserId.Should()
            .Be(first);
        winners
            .Single(w => w.Status != GiveawayWinnerStatus.Redrawn)
            .ViewerUserId.Should()
            .Be(first == one ? two : one);
    }

    // ─── Live refresh: every change publishes one GiveawayChangedEvent so open pages reload ──

    private static List<string> ChangesPublished(Harness harness, Guid giveawayId) =>
        [
            .. harness
                .Bus.ReceivedCalls()
                .Select(call => call.GetArguments()[0])
                .OfType<GiveawayChangedEvent>()
                .Where(e => e.GiveawayId == giveawayId && e.BroadcasterId == Tenant)
                .Select(e => e.Change),
        ];

    [Fact]
    public async Task Every_lifecycle_step_publishes_one_changed_event_in_order()
    {
        Harness harness = Build();
        Guid viewer = SeedViewer(harness.Db, "111");
        Guid other = SeedViewer(harness.Db, "222");

        Result<GiveawayDto> created = await harness.Service.CreateAsync(
            Tenant,
            new("Drop", GiveawayEntryMode.Keyword, Keyword: "!win"),
            CancellationToken.None
        );
        Guid id = created.Value.Id;
        await harness.Service.UpdateAsync(
            Tenant,
            id,
            new("Drop 2", GiveawayEntryMode.Keyword, Keyword: "!win"),
            CancellationToken.None
        );
        await harness.Service.OpenAsync(Tenant, id, CancellationToken.None);
        await harness.Service.EnterAsync(Tenant, id, viewer, CancellationToken.None);
        await harness.Service.EnterAsync(Tenant, id, other, CancellationToken.None);
        Result<IReadOnlyList<GiveawayWinnerDto>> drawn = await harness.Service.DrawAsync(
            Tenant,
            id,
            CancellationToken.None
        );
        await harness.Service.RedrawAsync(
            Tenant,
            id,
            drawn.Value.Single().Id,
            CancellationToken.None
        );
        await harness.Service.DeleteAsync(Tenant, id, CancellationToken.None);

        ChangesPublished(harness, id)
            .Should()
            .Equal(
                "created",
                "updated",
                "opened",
                "entered",
                "entered",
                "drawn",
                "redrawn",
                "deleted"
            );
    }

    [Fact]
    public async Task Closing_an_open_giveaway_publishes_a_closed_change()
    {
        Harness harness = Build();
        Guid id = await SeedOpenGiveawayAsync(harness);

        await harness.Service.CloseAsync(Tenant, id, CancellationToken.None);

        ChangesPublished(harness, id).Should().EndWith("closed");
    }

    [Fact]
    public async Task A_refused_step_publishes_no_changed_event()
    {
        Harness harness = Build();
        Guid id = await SeedOpenGiveawayAsync(harness);
        int before = ChangesPublished(harness, id).Count;

        await harness.Service.DrawAsync(Tenant, id, CancellationToken.None);

        ChangesPublished(harness, id)
            .Should()
            .HaveCount(before, "a draw with no entries changes nothing");
    }

    // ─── Pipeline ownership: a request must not bind a pipeline id from another channel ──

    [Fact]
    public async Task Create_refuses_a_pipeline_id_from_another_channel_and_persists_nothing()
    {
        Harness harness = Build();
        Guid otherChannel = Guid.NewGuid();
        Guid foreignPipelineId = Guid.NewGuid();
        harness.Db.Pipelines.Add(
            new()
            {
                Id = foreignPipelineId,
                BroadcasterId = otherChannel,
                Name = "someone else's pipeline",
                TriggerKind = "giveaway",
            }
        );
        await harness.Db.SaveChangesAsync();

        Result<GiveawayDto> created = await harness.Service.CreateAsync(
            Tenant,
            new(
                "Steal",
                GiveawayEntryMode.Keyword,
                Keyword: "!steal",
                PrizeMode: GiveawayPrizeMode.Pipeline,
                PrizePipelineId: foreignPipelineId
            ),
            CancellationToken.None
        );

        created.IsFailure.Should().BeTrue();
        created.ErrorCode.Should().Be("PIPELINE_NOT_IN_CHANNEL");
        (await harness.Db.Giveaways.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Update_refuses_a_pipeline_id_from_another_channel_and_leaves_the_giveaway_unchanged()
    {
        Harness harness = Build();
        Result<GiveawayDto> created = await harness.Service.CreateAsync(
            Tenant,
            new("Draft", GiveawayEntryMode.Keyword, Keyword: "!draft"),
            CancellationToken.None
        );
        created.IsSuccess.Should().BeTrue(created.ErrorMessage);
        Guid otherChannel = Guid.NewGuid();
        Guid foreignPipelineId = Guid.NewGuid();
        harness.Db.Pipelines.Add(
            new()
            {
                Id = foreignPipelineId,
                BroadcasterId = otherChannel,
                Name = "someone else's pipeline",
                TriggerKind = "giveaway",
            }
        );
        await harness.Db.SaveChangesAsync();

        Result<GiveawayDto> updated = await harness.Service.UpdateAsync(
            Tenant,
            created.Value.Id,
            new(
                "Draft",
                GiveawayEntryMode.Keyword,
                Keyword: "!draft",
                PrizeMode: GiveawayPrizeMode.Pipeline,
                PrizePipelineId: foreignPipelineId
            ),
            CancellationToken.None
        );

        updated.IsFailure.Should().BeTrue();
        updated.ErrorCode.Should().Be("PIPELINE_NOT_IN_CHANNEL");
        Result<GiveawayDto> fetched = await harness.Service.GetAsync(
            Tenant,
            created.Value.Id,
            CancellationToken.None
        );
        fetched.Value.PrizePipelineId.Should().BeNull();
    }

    [Fact]
    public async Task An_unverifiable_follower_requirement_is_rejected_at_configuration()
    {
        Harness harness = Build();

        Result<GiveawayDto> created = await harness.Service.CreateAsync(
            Tenant,
            new(
                "Bad Config",
                GiveawayEntryMode.Keyword,
                Keyword: "!win",
                EligibilityJson: """{"require_follower":true}"""
            ),
            CancellationToken.None
        );

        created.IsFailure.Should().BeTrue("an unenforceable filter must never be silently ignored");
        created.ErrorCode.Should().Be("VALIDATION_FAILED");
    }

    [Fact]
    public async Task A_paid_code_pool_giveaway_is_refused_unless_the_18plus_gate_is_on()
    {
        Harness harness = Build();

        Result<GiveawayDto> refused = await harness.Service.CreateAsync(
            Tenant,
            new(
                "Keys For Points",
                GiveawayEntryMode.Keyword,
                Keyword: "!win",
                EntryCost: 25,
                PrizeMode: GiveawayPrizeMode.CodePool,
                PrizeCodePoolId: Guid.CreateVersion7()
            ),
            CancellationToken.None
        );

        refused
            .IsFailure.Should()
            .BeTrue("a code_pool prize has real-world value — charging entry for it is gambling");
        refused.ErrorCode.Should().Be("VALUE_OUT_PAID_ENTRY");

        Result<GiveawayDto> accepted = await harness.Service.CreateAsync(
            Tenant,
            new(
                "Keys For Points (gated)",
                GiveawayEntryMode.Keyword,
                Keyword: "!win2",
                EntryCost: 25,
                PrizeMode: GiveawayPrizeMode.CodePool,
                PrizeCodePoolId: Guid.CreateVersion7(),
                Requires18Plus: true
            ),
            CancellationToken.None
        );

        accepted.IsSuccess.Should().BeTrue(accepted.ErrorMessage);
        accepted.Value.Requires18Plus.Should().BeTrue();
    }

    [Fact]
    public async Task A_scheduled_close_time_in_the_past_is_refused()
    {
        Harness harness = Build();

        Result<GiveawayDto> refused = await harness.Service.CreateAsync(
            Tenant,
            new(
                "Backwards Schedule",
                GiveawayEntryMode.Keyword,
                Keyword: "!win",
                ScheduledCloseAt: DateTime.UtcNow.AddMinutes(-5)
            ),
            CancellationToken.None
        );

        refused
            .IsFailure.Should()
            .BeTrue("a target that already passed can never auto-close anything");
        refused.ErrorCode.Should().Be("VALIDATION_FAILED");
    }

    [Fact]
    public async Task A_scheduled_close_time_in_the_future_round_trips()
    {
        Harness harness = Build();
        DateTime target = DateTime.UtcNow.AddHours(1);

        Result<GiveawayDto> created = await harness.Service.CreateAsync(
            Tenant,
            new(
                "Timed Giveaway",
                GiveawayEntryMode.Keyword,
                Keyword: "!win",
                ScheduledCloseAt: target
            ),
            CancellationToken.None
        );

        created.IsSuccess.Should().BeTrue(created.ErrorMessage);
        created.Value.ScheduledCloseAt.Should().Be(target);
        created
            .Value.ClosesAt.Should()
            .BeNull("ClosesAt records an ACTUAL close, never the still-pending target");
    }

    [Fact]
    public async Task Entering_a_gated_giveaway_without_age_consent_is_rejected()
    {
        Harness harness = Build(ageConsentGranted: false);
        Guid giveawayId = await SeedOpenGiveawayAsync(
            harness,
            new(
                "Keys For Points",
                GiveawayEntryMode.Keyword,
                Keyword: "!win",
                EntryCost: 25,
                PrizeMode: GiveawayPrizeMode.CodePool,
                PrizeCodePoolId: Guid.CreateVersion7(),
                Requires18Plus: true
            )
        );
        Guid viewer = SeedViewer(harness.Db, "111");

        Result<GiveawayEntryDto> entered = await harness.Service.EnterAsync(
            Tenant,
            giveawayId,
            viewer,
            CancellationToken.None
        );

        entered.IsFailure.Should().BeTrue();
        entered.ErrorCode.Should().Be("AGE_CONSENT_REQUIRED");
        harness
            .Db.GiveawayEntries.Any()
            .Should()
            .BeFalse("a gated entry must never be minted without consent");
    }

    [Fact]
    public async Task Entering_a_gated_giveaway_with_age_consent_succeeds()
    {
        Harness harness = Build(ageConsentGranted: true);
        Guid giveawayId = await SeedOpenGiveawayAsync(
            harness,
            new(
                "Keys For Points",
                GiveawayEntryMode.Keyword,
                Keyword: "!win",
                EntryCost: 25,
                PrizeMode: GiveawayPrizeMode.CodePool,
                PrizeCodePoolId: Guid.CreateVersion7(),
                Requires18Plus: true
            )
        );
        Guid viewer = SeedViewer(harness.Db, "111");

        Result<GiveawayEntryDto> entered = await harness.Service.EnterAsync(
            Tenant,
            giveawayId,
            viewer,
            CancellationToken.None
        );

        entered.IsSuccess.Should().BeTrue(entered.ErrorMessage);
    }

    [Fact]
    public async Task Entry_is_deduped_and_a_paid_entry_links_its_ledger_debit()
    {
        Harness harness = Build();
        Guid giveawayId = await SeedOpenGiveawayAsync(
            harness,
            new("Paid Drop", GiveawayEntryMode.Keyword, Keyword: "!win", EntryCost: 25)
        );
        Guid viewer = SeedViewer(harness.Db, "111");

        Result<GiveawayEntryDto> first = await harness.Service.EnterAsync(
            Tenant,
            giveawayId,
            viewer,
            CancellationToken.None
        );
        Result<GiveawayEntryDto> second = await harness.Service.EnterAsync(
            Tenant,
            giveawayId,
            viewer,
            CancellationToken.None
        );

        first.IsSuccess.Should().BeTrue(first.ErrorMessage);
        second.IsFailure.Should().BeTrue();
        second.ErrorCode.Should().Be("ALREADY_ENTERED");

        GiveawayEntry entry = harness.Db.GiveawayEntries.Single();
        entry.EntryCostLedgerEntryId.Should().Be(42, "the debit's ledger id is the audit link");
        await harness
            .Accounts.Received(1)
            .PostLedgerEntryAsync(
                Tenant,
                Arg.Is<PostLedgerEntryCommand>(c =>
                    c.Amount == -25
                    && c.EntryType == nameof(CurrencyEntryType.SpendGiveaway)
                    && c.ViewerUserId == viewer
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_viewer_cannot_hold_more_entries_than_the_giveaway_allows()
    {
        Harness harness = Build();
        Guid giveawayId = await SeedOpenGiveawayAsync(
            harness,
            new("Double Drop", GiveawayEntryMode.Keyword, Keyword: "!win", MaxEntriesPerUser: 2)
        );
        Guid viewer = SeedViewer(harness.Db, "111");
        Guid other = SeedViewer(harness.Db, "222");

        Result<GiveawayEntryDto> first = await harness.Service.EnterAsync(
            Tenant,
            giveawayId,
            viewer,
            CancellationToken.None
        );
        Result<GiveawayEntryDto> second = await harness.Service.EnterAsync(
            Tenant,
            giveawayId,
            viewer,
            CancellationToken.None
        );
        Result<GiveawayEntryDto> third = await harness.Service.EnterAsync(
            Tenant,
            giveawayId,
            viewer,
            CancellationToken.None
        );
        Result<GiveawayEntryDto> otherViewer = await harness.Service.EnterAsync(
            Tenant,
            giveawayId,
            other,
            CancellationToken.None
        );

        first.IsSuccess.Should().BeTrue(first.ErrorMessage);
        second.IsSuccess.Should().BeTrue(second.ErrorMessage);
        third.IsFailure.Should().BeTrue("a third entry is above the limit of 2");
        third.ErrorCode.Should().Be("ALREADY_ENTERED");
        third.ErrorMessage.Should().Contain("2", "the refusal tells the viewer the limit");
        otherViewer.IsSuccess.Should().BeTrue(otherViewer.ErrorMessage);

        GiveawayEntry held = harness.Db.GiveawayEntries.Single(e => e.ViewerUserId == viewer);
        held.EntryCount.Should().Be(2, "the refused third entry is not stored");
        held.TicketCount.Should().Be(2, "each entry adds its own tickets to the draw pool");
        second.Value.TicketCount.Should().Be(2, "the second entry reports the tickets now held");
        harness.Db.GiveawayEntries.Single(e => e.ViewerUserId == other).EntryCount.Should().Be(1);
    }

    [Fact]
    public async Task Every_paid_extra_entry_posts_its_own_debit_and_a_refused_one_posts_none()
    {
        Harness harness = Build();
        Guid giveawayId = await SeedOpenGiveawayAsync(
            harness,
            new(
                "Paid Double",
                GiveawayEntryMode.Keyword,
                Keyword: "!win",
                EntryCost: 25,
                MaxEntriesPerUser: 2
            )
        );
        Guid viewer = SeedViewer(harness.Db, "111");

        await harness.Service.EnterAsync(Tenant, giveawayId, viewer, CancellationToken.None);
        await harness.Service.EnterAsync(Tenant, giveawayId, viewer, CancellationToken.None);
        Result<GiveawayEntryDto> third = await harness.Service.EnterAsync(
            Tenant,
            giveawayId,
            viewer,
            CancellationToken.None
        );

        third.IsFailure.Should().BeTrue();
        await harness
            .Accounts.Received(2)
            .PostLedgerEntryAsync(
                Tenant,
                Arg.Is<PostLedgerEntryCommand>(c => c.Amount == -25 && c.ViewerUserId == viewer),
                Arg.Any<CancellationToken>()
            );
        await harness
            .Accounts.Received(1)
            .PostLedgerEntryAsync(
                Tenant,
                Arg.Is<PostLedgerEntryCommand>(c =>
                    c.IdempotencyKey == $"giveaway-entry:{giveawayId}:{viewer}"
                ),
                Arg.Any<CancellationToken>()
            );
        await harness
            .Accounts.Received(1)
            .PostLedgerEntryAsync(
                Tenant,
                Arg.Is<PostLedgerEntryCommand>(c =>
                    c.IdempotencyKey == $"giveaway-entry:{giveawayId}:{viewer}:2"
                ),
                Arg.Any<CancellationToken>()
            );
        harness.Db.GiveawayEntries.Single().EntryCount.Should().Be(2);
    }

    [Fact]
    public async Task A_broke_viewer_is_rejected_and_no_entry_row_is_written()
    {
        Harness harness = Build();
        Guid giveawayId = await SeedOpenGiveawayAsync(
            harness,
            new("Paid Drop", GiveawayEntryMode.Keyword, Keyword: "!win", EntryCost: 25)
        );
        Guid viewer = SeedViewer(harness.Db, "111");
        harness
            .Accounts.PostLedgerEntryAsync(
                Arg.Any<Guid>(),
                Arg.Any<PostLedgerEntryCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<CurrencyLedgerEntryDto>("broke", "INSUFFICIENT_FUNDS"));

        Result<GiveawayEntryDto> entered = await harness.Service.EnterAsync(
            Tenant,
            giveawayId,
            viewer,
            CancellationToken.None
        );

        entered.IsFailure.Should().BeTrue();
        entered.ErrorCode.Should().Be("INSUFFICIENT_FUNDS");
        harness.Db.GiveawayEntries.Any().Should().BeFalse("a failed debit must not mint an entry");
    }

    [Fact]
    public async Task GetEntriesAsync_lists_entrants_newest_first()
    {
        Harness harness = Build();
        Guid giveawayId = await SeedOpenGiveawayAsync(harness);
        Guid first = SeedViewer(harness.Db, "111");
        Guid second = SeedViewer(harness.Db, "222");
        (await harness.Service.EnterAsync(Tenant, giveawayId, first, CancellationToken.None))
            .IsSuccess.Should()
            .BeTrue();
        // Entry ordering is by UUIDv7 id (newest first): two entries minted within the same millisecond tie
        // on their timestamp prefix and fall back to random tail bits, so force them into different ticks.
        await Task.Delay(2);
        (await harness.Service.EnterAsync(Tenant, giveawayId, second, CancellationToken.None))
            .IsSuccess.Should()
            .BeTrue();

        Result<PagedList<GiveawayEntryDto>> page = await harness.Service.GetEntriesAsync(
            Tenant,
            giveawayId,
            new(),
            CancellationToken.None
        );

        page.IsSuccess.Should().BeTrue(page.ErrorMessage);
        page.Value.TotalCount.Should().Be(2);
        page.Value.Items.Should().HaveCount(2);
        page.Value.Items[0]
            .ViewerUserId.Should()
            .Be(second, "newest first — the second entrant lists before the first");
        page.Value.Items.Should().OnlyContain(e => e.GiveawayId == giveawayId);
    }

    [Fact]
    public async Task Eligibility_rejects_a_non_sub_when_subs_only()
    {
        Harness harness = Build();
        Guid giveawayId = await SeedOpenGiveawayAsync(
            harness,
            new(
                "Subs Only",
                GiveawayEntryMode.Keyword,
                Keyword: "!win",
                EligibilityJson: """{"require_sub":true}"""
            )
        );
        Guid pleb = SeedViewer(harness.Db, "111");
        Guid sub = SeedViewer(harness.Db, "222", CommunityStanding.Subscriber, subTier: "1000");

        Result<GiveawayEntryDto> rejected = await harness.Service.EnterAsync(
            Tenant,
            giveawayId,
            pleb,
            CancellationToken.None
        );
        Result<GiveawayEntryDto> accepted = await harness.Service.EnterAsync(
            Tenant,
            giveawayId,
            sub,
            CancellationToken.None
        );

        rejected.IsFailure.Should().BeTrue();
        rejected.ErrorCode.Should().Be("NOT_ELIGIBLE");
        accepted.IsSuccess.Should().BeTrue(accepted.ErrorMessage);
    }

    [Fact]
    public async Task Least_account_age_reads_the_twitch_account_date_not_the_bot_row_date()
    {
        DateTime now = DateTime.UtcNow;
        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        users
            .GetUsersByIdsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
                Result.Success<IReadOnlyList<TwitchUser>>([
                    new(
                        call.Arg<IReadOnlyList<string>>()[0],
                        "login",
                        "Login",
                        "",
                        "",
                        "",
                        "",
                        "",
                        0,
                        (call.Arg<IReadOnlyList<string>>()[0] == "111") switch
                        {
                            true => now.AddDays(-10),
                            false => now.AddYears(-5),
                        }
                    ),
                ])
            );
        Harness harness = Build(users: users);
        Guid giveawayId = await SeedOpenGiveawayAsync(
            harness,
            new(
                "Old Accounts",
                GiveawayEntryMode.Keyword,
                Keyword: "!win",
                EligibilityJson: """{"min_account_age_days":365}"""
            )
        );
        // Opposite order: the bot saw 111 two years ago on a 10-day-old Twitch account, 222 yesterday on a 5-year-old one.
        Guid newAccountKnownLong = SeedViewer(harness.Db, "111");
        Guid oldAccountKnownBriefly = SeedViewer(harness.Db, "222");
        harness.Db.Users.Single(u => u.Id == newAccountKnownLong).CreatedAt = now.AddYears(-2);
        harness.Db.Users.Single(u => u.Id == oldAccountKnownBriefly).CreatedAt = now.AddDays(-1);
        harness.Db.SaveChanges();

        Result<GiveawayEntryDto> rejected = await harness.Service.EnterAsync(
            Tenant,
            giveawayId,
            newAccountKnownLong,
            CancellationToken.None
        );
        Result<GiveawayEntryDto> accepted = await harness.Service.EnterAsync(
            Tenant,
            giveawayId,
            oldAccountKnownBriefly,
            CancellationToken.None
        );

        rejected.IsFailure.Should().BeTrue("the Twitch account is 10 days old");
        rejected.ErrorCode.Should().Be("NOT_ELIGIBLE");
        accepted.IsSuccess.Should().BeTrue(accepted.ErrorMessage);
        harness
            .Db.Users.Single(u => u.Id == oldAccountKnownBriefly)
            .AccountCreatedAt.Should()
            .BeCloseTo(now.AddYears(-5), TimeSpan.FromSeconds(1), "the Twitch date is kept");
    }

    [Fact]
    public async Task Sub_luck_weighting_assigns_the_configured_tickets()
    {
        Harness harness = Build();
        Guid giveawayId = await SeedOpenGiveawayAsync(
            harness,
            new(
                "Weighted",
                GiveawayEntryMode.Keyword,
                Keyword: "!win",
                WeightingJson: """{"sub_t1":2,"sub_t3":4,"vip":2}"""
            )
        );
        Guid pleb = SeedViewer(harness.Db, "111");
        Guid t3 = SeedViewer(harness.Db, "333", CommunityStanding.Subscriber, subTier: "3000");

        Result<GiveawayEntryDto> plebEntry = await harness.Service.EnterAsync(
            Tenant,
            giveawayId,
            pleb,
            CancellationToken.None
        );
        Result<GiveawayEntryDto> t3Entry = await harness.Service.EnterAsync(
            Tenant,
            giveawayId,
            t3,
            CancellationToken.None
        );

        plebEntry.Value.TicketCount.Should().Be(1, "unweighted viewers hold one ticket");
        t3Entry.Value.TicketCount.Should().Be(4, "a T3 sub gets the configured multiple");
    }

    [Fact]
    public async Task Draw_appends_distinct_winners_never_the_broadcaster_and_publishes_the_event()
    {
        Harness harness = Build();
        Guid giveawayId = await SeedOpenGiveawayAsync(
            harness,
            new("Two Winners", GiveawayEntryMode.Keyword, Keyword: "!win", WinnerCount: 2)
        );

        // The OWNER enters too — the draw must never pick them (D4).
        User ownerUser = new()
        {
            Id = Owner,
            Username = "streamer",
            UsernameNormalized = "streamer",
            DisplayName = "Streamer",
            TwitchUserId = "tw-1",
        };
        harness.Db.Users.Add(ownerUser);
        harness.Db.SaveChanges();
        await harness.Service.EnterAsync(Tenant, giveawayId, Owner, CancellationToken.None);
        Guid v1 = SeedViewer(harness.Db, "111");
        Guid v2 = SeedViewer(harness.Db, "222");
        Guid v3 = SeedViewer(harness.Db, "333");
        foreach (Guid viewer in (Guid[])[v1, v2, v3])
            (await harness.Service.EnterAsync(Tenant, giveawayId, viewer, CancellationToken.None))
                .IsSuccess.Should()
                .BeTrue();

        Result<IReadOnlyList<GiveawayWinnerDto>> drawn = await harness.Service.DrawAsync(
            Tenant,
            giveawayId,
            CancellationToken.None
        );

        drawn.IsSuccess.Should().BeTrue(drawn.ErrorMessage);
        drawn.Value.Should().HaveCount(2);
        drawn.Value.Select(w => w.ViewerUserId).Should().OnlyHaveUniqueItems();
        drawn.Value.Select(w => w.ViewerUserId).Should().NotContain(Owner);

        harness.Db.GiveawayWinners.Count().Should().Be(2);
        harness.Db.Giveaways.Single().Status.Should().Be(GiveawayStatus.Drawn);
        await harness
            .Fulfillment.Received(2)
            .DeliverAsync(
                Arg.Any<Giveaway>(),
                Arg.Any<GiveawayWinner>(),
                Arg.Any<CancellationToken>()
            );
        await harness
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<GiveawayDrawnEvent>(e =>
                    e.GiveawayId == giveawayId && e.WinnerUserIds.Count == 2 && e.EntryCount == 4
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Code_pool_exhaustion_is_flagged_loudly_not_silently()
    {
        Harness harness = Build();
        Guid poolId = Guid.CreateVersion7();
        Guid giveawayId = await SeedOpenGiveawayAsync(
            harness,
            new(
                "Keys",
                GiveawayEntryMode.Keyword,
                Keyword: "!win",
                PrizeMode: GiveawayPrizeMode.CodePool,
                PrizeCodePoolId: poolId
            )
        );
        Guid v1 = SeedViewer(harness.Db, "111");
        await harness.Service.EnterAsync(Tenant, giveawayId, v1, CancellationToken.None);
        // The fulfillment substitute assigns NO code (pool empty) — the draw must surface it.

        Result<IReadOnlyList<GiveawayWinnerDto>> drawn = await harness.Service.DrawAsync(
            Tenant,
            giveawayId,
            CancellationToken.None
        );

        drawn.IsFailure.Should().BeTrue();
        drawn.ErrorCode.Should().Be("CODE_POOL_EXHAUSTED");
        harness
            .Db.GiveawayWinners.Count()
            .Should()
            .Be(1, "the winner still stands, flagged un-coded");
    }

    [Fact]
    public async Task ActiveViewers_pool_includes_a_viewer_who_only_chatted_on_a_non_twitch_platform()
    {
        Harness harness = Build();
        Guid giveawayId = await SeedOpenGiveawayAsync(
            harness,
            new("Chat Drop", GiveawayEntryMode.ActiveViewers, WinnerCount: 1)
        );

        // A viewer whose ONLY proven identity + chat activity is on Kick — never Twitch.
        Guid kickViewerId = Guid.CreateVersion7();
        harness.Db.Users.Add(
            new()
            {
                Id = kickViewerId,
                Username = "kick-viewer",
                UsernameNormalized = "kick-viewer",
                DisplayName = "Kick Viewer",
            }
        );
        harness.Db.UserIdentities.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                UserId = kickViewerId,
                Provider = AuthEnums.Platform.Kick,
                ProviderUserId = "kick-999",
                ProviderUsername = "kick-viewer",
                IsPrimary = true,
                LinkedAt = DateTime.UtcNow,
            }
        );
        harness.Db.ChatMessages.Add(
            new()
            {
                Id = "kick-msg-1",
                BroadcasterId = Tenant,
                Provider = AuthEnums.Platform.Kick,
                UserId = "kick-999",
                Username = "kick-viewer",
                DisplayName = "Kick Viewer",
                UserType = "viewer",
                Message = "hi from Kick",
                CreatedAt = DateTime.UtcNow,
            }
        );
        harness.Db.SaveChanges();

        Result<IReadOnlyList<GiveawayWinnerDto>> drawn = await harness.Service.DrawAsync(
            Tenant,
            giveawayId,
            CancellationToken.None
        );

        drawn.IsSuccess.Should().BeTrue(drawn.ErrorMessage);
        drawn.Value.Should().ContainSingle(w => w.ViewerUserId == kickViewerId);
        GiveawayWinner winnerRow = harness.Db.GiveawayWinners.Single();
        winnerRow.ViewerUserId.Should().Be(kickViewerId);
        winnerRow
            .Provider.Should()
            .Be(AuthEnums.Platform.Kick, "the entrant chatted on Kick, not Twitch");
        winnerRow.ProviderUserId.Should().Be("kick-999");
    }

    [Fact]
    public async Task Redraw_marks_the_target_and_draws_a_replacement_excluding_all_prior_winners()
    {
        Harness harness = Build();
        Guid giveawayId = await SeedOpenGiveawayAsync(harness);
        Guid v1 = SeedViewer(harness.Db, "111");
        Guid v2 = SeedViewer(harness.Db, "222");
        foreach (Guid viewer in (Guid[])[v1, v2])
            await harness.Service.EnterAsync(Tenant, giveawayId, viewer, CancellationToken.None);

        Result<IReadOnlyList<GiveawayWinnerDto>> drawn = await harness.Service.DrawAsync(
            Tenant,
            giveawayId,
            CancellationToken.None
        );
        GiveawayWinnerDto original = drawn.Value.Single();

        Result<GiveawayWinnerDto> replacement = await harness.Service.RedrawAsync(
            Tenant,
            giveawayId,
            original.Id,
            CancellationToken.None
        );

        replacement.IsSuccess.Should().BeTrue(replacement.ErrorMessage);
        replacement.Value.IsRedraw.Should().BeTrue();
        replacement
            .Value.ViewerUserId.Should()
            .NotBe(original.ViewerUserId, "a replacement can never repeat a prior winner");

        // Append-only: the original row still exists, marked redrawn — never rewritten.
        harness.Db.GiveawayWinners.Count().Should().Be(2);
        harness
            .Db.GiveawayWinners.Single(w => w.Id == original.Id)
            .Status.Should()
            .Be(GiveawayWinnerStatus.Redrawn);
        await harness
            .Fulfillment.Received(2)
            .DeliverAsync(
                Arg.Any<Giveaway>(),
                Arg.Any<GiveawayWinner>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData(null, null, 1)] // unweighted
    [InlineData("""{"sub_t1":2,"sub_t3":4}""", "1000", 2)]
    [InlineData("""{"sub_t1":2,"sub_t3":4}""", "3000", 4)]
    public void Compute_tickets_matches_the_configured_weighting(
        string? weighting,
        string? subTier,
        int expected
    )
    {
        ChannelCommunityStanding? standing = (subTier is null) switch
        {
            true => null,
            false => new ChannelCommunityStanding
            {
                Standing = CommunityStanding.Subscriber,
                LevelValue = 2,
                SubTier = subTier,
            },
        };
        GiveawayService.ComputeTickets(weighting, standing).Should().Be(expected);
    }
}
