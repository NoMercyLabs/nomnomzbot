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

using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Trust.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Trust;
using NomNomzBot.Domain.Trust.Entities;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.EventHandlers;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// Proves the J.4/J.5 projections (moderation.md §3.8): actions roll up into the per-viewer history; heat
/// accrues its §3.8 deltas with 24h-half-life decay and fires the threshold event ONLY on an upward
/// crossing; trust re-derives from the rollup through the SHARED calculator (a banned viewer scores lower
/// than a clean one); an unknown subject projects nothing; and a rebuild reproduces the rollup from the
/// recorded actions with heat reset.
/// </summary>
public sealed class ModerationProjectionServiceTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000ee01");
    private static readonly Guid Subject = Guid.Parse("0192a000-0000-7000-8000-00000000ee02");
    private const string SubjectTwitchId = "viewer-42";
    private static readonly DateTime T0 = new(2026, 7, 17, 6, 0, 0, DateTimeKind.Utc);

    private static (
        ModerationProjectionService Sut,
        ModerationServiceTestDbContext Db,
        RecordingEventBus Bus
    ) Build(int threshold = 80, TrustPolicy? policy = null)
    {
        ModerationServiceTestDbContext db = ModerationServiceTestDbContext.New();
        IModerationService moderation = Substitute.For<IModerationService>();
        moderation
            .GetAutomodConfigAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new AutomodConfigDto(
                        new(false, []),
                        new(false, 0),
                        new(false, []),
                        new(false, 0),
                        threshold
                    )
                )
            );
        RecordingEventBus bus = new();
        // Defaults unless a test supplies a tuned policy — which is what keeps every existing
        // expectation in this file valid unchanged.
        ITrustPolicyService trustPolicy = Substitute.For<ITrustPolicyService>();
        trustPolicy
            .GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(policy ?? TrustScoreCalculator.DefaultPolicy);
        ModerationProjectionService sut = new(
            db,
            moderation,
            trustPolicy,
            bus,
            new FakeTimeProvider(new(T0)),
            NullLogger<ModerationProjectionService>.Instance,
            new UserIdentityService(
                db,
                Substitute.For<IServiceScopeFactory>(),
                TimeProvider.System,
                bus
            )
        );
        return (sut, db, bus);
    }

    private static async Task SeedSubjectAsync(ModerationServiceTestDbContext db)
    {
        db.Users.Add(
            new()
            {
                Id = Subject,
                TwitchUserId = SubjectTwitchId,
                Username = "viewer42",
                UsernameNormalized = "viewer42",
                DisplayName = "Viewer42",
                CreatedAt = T0.AddYears(-2), // 24 months of tenure — the trust base signal
            }
        );
        db.UserIdentities.Add(
            new()
            {
                UserId = Subject,
                Provider = AuthEnums.Platform.Twitch,
                ProviderUserId = SubjectTwitchId,
                ProviderUsername = "viewer42",
            }
        );
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task A_kick_subject_is_resolved_through_their_kick_identity()
    {
        (ModerationProjectionService sut, ModerationServiceTestDbContext db, _) = Build();
        await SeedSubjectAsync(db);
        Guid kickUser = Guid.NewGuid();
        db.Users.Add(
            new()
            {
                Id = kickUser,
                Username = "kicker",
                UsernameNormalized = "kicker",
                DisplayName = "Kicker",
            }
        );
        db.UserIdentities.Add(
            new()
            {
                UserId = kickUser,
                Provider = AuthEnums.Platform.Kick,
                ProviderUserId = "kick-9",
                ProviderUsername = "kicker",
            }
        );
        await db.SaveChangesAsync();

        Result result = await sut.ApplyActionAsync(
            Channel,
            "kick-9",
            "ban",
            T0,
            subjectProvider: AuthEnums.Platform.Kick
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        UserModerationHistory history = await db.UserModerationHistories.SingleAsync();
        history.SubjectUserId.Should().Be(kickUser);
        history.BanCount.Should().Be(1);

        // An acknowledgement without a warning gets its own entry; both name the platform.
        await sut.AcknowledgeWarningAsync(Channel, "kick-9", T0, AuthEnums.Platform.Kick);
        List<string?> platforms = await db
            .ModerationHistoryEntries.Select(entry => entry.Provider)
            .ToListAsync();
        platforms.Should().Equal(AuthEnums.Platform.Kick, AuthEnums.Platform.Kick);
    }

    [Fact]
    public async Task A_kick_subject_never_lands_on_a_twitch_user_with_the_same_id()
    {
        (ModerationProjectionService sut, ModerationServiceTestDbContext db, _) = Build();
        await SeedSubjectAsync(db);

        Result result = await sut.ApplyActionAsync(
            Channel,
            SubjectTwitchId,
            "ban",
            T0,
            subjectProvider: AuthEnums.Platform.Kick
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        (await db.UserModerationHistories.CountAsync()).Should().Be(0);
        (await db.ModerationHistoryEntries.CountAsync()).Should().Be(0);
    }

    /// <summary>The clean-slate score for the same tenure the seeded subject has.</summary>
    private static double CleanScoreAt(DateTime nowUtc) =>
        TrustScoreCalculator.Calculate(
            new() { AccountAgeMonths = (nowUtc - T0.AddYears(-2)).TotalDays / 30.44 }
        );

    [Fact]
    public async Task A_verified_YouTube_channel_scores_the_policy_boost_above_an_unverified_one()
    {
        (ModerationProjectionService verifiedSut, ModerationServiceTestDbContext verifiedDb, _) =
            Build();
        await SeedSubjectAsync(verifiedDb);
        (await verifiedDb.Users.SingleAsync()).IsYouTubeChannelVerified = true;
        await verifiedDb.SaveChangesAsync();
        (ModerationProjectionService plainSut, ModerationServiceTestDbContext plainDb, _) = Build();
        await SeedSubjectAsync(plainDb);

        // A warn keeps the score inside the [0, 100] clamp; a ban floors both to 0 and hides the boost.
        await verifiedSut.ApplyActionAsync(Channel, SubjectTwitchId, "warn", T0);
        await plainSut.ApplyActionAsync(Channel, SubjectTwitchId, "warn", T0);

        decimal verified = (await verifiedDb.UserTrustScores.SingleAsync()).TrustScore;
        decimal plain = (await plainDb.UserTrustScores.SingleAsync()).TrustScore;
        plain.Should().BeInRange(1m, 89m, "the boost must land inside the clamp to be measured");
        (verified - plain)
            .Should()
            .Be((decimal)TrustScoreCalculator.DefaultPolicy.VerifiedYouTubeBoost);
    }

    [Fact]
    public async Task A_ban_rolls_up_heats_40_and_drops_the_trust_below_a_clean_slate()
    {
        (ModerationProjectionService sut, ModerationServiceTestDbContext db, _) = Build();
        await SeedSubjectAsync(db);

        Result result = await sut.ApplyActionAsync(Channel, SubjectTwitchId, "ban", T0);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        UserModerationHistory history = await db.UserModerationHistories.SingleAsync();
        history.BanCount.Should().Be(1);
        history.LastActionType.Should().Be("ban");
        history.FirstSeenAt.Should().Be(T0);
        history.SubjectUserId.Should().Be(Subject);

        UserTrustScore score = await db.UserTrustScores.SingleAsync();
        score.HeatScore.Should().Be(40m, "a ban accrues +40 heat");
        score.LastHeatEventAt.Should().Be(T0);

        // The SHARED calculator penalizes the ban: a clean viewer of EQUAL tenure scores strictly higher.
        ((double)score.TrustScore)
            .Should()
            .BeLessThan(CleanScoreAt(T0));
    }

    [Fact]
    public async Task A_tuned_heat_delta_is_the_heat_a_ban_actually_accrues()
    {
        // S-OWN23 T2: the channel's policy — not a constant in the service — decides what an offence
        // costs. A channel that halves the ban delta must see exactly half the heat. Asserted against
        // a NON-DEFAULT value, so a service that ignored the policy would report the shipped 40.
        TrustPolicy lenient = new() { HeatDeltaBan = 20m };
        (ModerationProjectionService sut, ModerationServiceTestDbContext db, _) = Build(
            policy: lenient
        );
        await SeedSubjectAsync(db);

        await sut.ApplyActionAsync(Channel, SubjectTwitchId, "ban", T0);

        UserTrustScore score = await db.UserTrustScores.SingleAsync();
        score
            .HeatScore.Should()
            .Be(20m, "the channel's own ban delta is what accrues, not the default 40");
    }

    [Fact]
    public async Task A_tuned_heat_half_life_changes_how_fast_heat_decays()
    {
        // Half-life 12h instead of 24h: the same 24h gap now halves the heat twice, not once.
        TrustPolicy fastCooling = new() { HeatHalfLifeHours = 12.0 };
        (ModerationProjectionService sut, ModerationServiceTestDbContext db, _) = Build(
            policy: fastCooling
        );
        await SeedSubjectAsync(db);

        await sut.ApplyActionAsync(Channel, SubjectTwitchId, "ban", T0); // heat 40
        await sut.ApplyActionAsync(Channel, SubjectTwitchId, "timeout", T0.AddHours(24)); // 10 + 15

        UserTrustScore score = await db.UserTrustScores.SingleAsync();
        score
            .HeatScore.Should()
            .BeApproximately(
                25m,
                0.01m,
                "at a 12h half-life 40 quarters to 10 over 24h, then +15 — the default 24h would give 35"
            );
    }

    [Fact]
    public async Task Heat_decays_with_a_24h_half_life_between_events()
    {
        (ModerationProjectionService sut, ModerationServiceTestDbContext db, _) = Build();
        await SeedSubjectAsync(db);

        await sut.ApplyActionAsync(Channel, SubjectTwitchId, "ban", T0); // heat 40
        await sut.ApplyActionAsync(Channel, SubjectTwitchId, "timeout", T0.AddHours(24)); // 20 + 15

        UserTrustScore score = await db.UserTrustScores.SingleAsync();
        score.HeatScore.Should().BeApproximately(35m, 0.01m, "40 halves to 20 over 24h, then +15");
        UserModerationHistory history = await db.UserModerationHistories.SingleAsync();
        history.BanCount.Should().Be(1);
        history.TimeoutCount.Should().Be(1);
    }

    [Fact]
    public async Task The_threshold_event_fires_only_on_the_upward_crossing()
    {
        (
            ModerationProjectionService sut,
            ModerationServiceTestDbContext db,
            RecordingEventBus bus
        ) = Build(threshold: 50);
        await SeedSubjectAsync(db);

        // 40 < 50: no event yet.
        await sut.ApplyActionAsync(Channel, SubjectTwitchId, "ban", T0);
        bus.Published.OfType<UserHeatThresholdCrossedEvent>().Should().BeEmpty();

        // ~40 + 40 = ~80 ≥ 50: the crossing — exactly one event.
        await sut.ApplyActionAsync(Channel, SubjectTwitchId, "ban", T0.AddMinutes(5));
        UserHeatThresholdCrossedEvent crossed = bus
            .Published.OfType<UserHeatThresholdCrossedEvent>()
            .Single();
        crossed.Threshold.Should().Be(50);
        crossed.SubjectUserId.Should().Be(Subject);

        // Still above the threshold: NO second event while heat stays high.
        await sut.ApplyActionAsync(Channel, SubjectTwitchId, "timeout", T0.AddMinutes(10));
        bus.Published.OfType<UserHeatThresholdCrossedEvent>().Should().HaveCount(1);
    }

    [Fact]
    public async Task An_unknown_subject_and_a_heatless_action_project_sanely()
    {
        (ModerationProjectionService sut, ModerationServiceTestDbContext db, _) = Build();
        await SeedSubjectAsync(db);

        // Unknown Twitch id: skipped outright.
        (await sut.ApplyActionAsync(Channel, "stranger-99", "ban", T0))
            .IsSuccess.Should()
            .BeTrue();
        (await db.UserModerationHistories.CountAsync()).Should().Be(0);

        // A warn counts in the rollup but accrues no heat.
        await sut.ApplyActionAsync(Channel, SubjectTwitchId, "warn", T0);
        (await db.UserModerationHistories.SingleAsync()).WarningCount.Should().Be(1);
        (await db.UserTrustScores.SingleAsync()).HeatScore.Should().Be(0m);
    }

    [Fact]
    public async Task The_user_context_read_surfaces_the_projected_history_and_trust()
    {
        (ModerationProjectionService sut, ModerationServiceTestDbContext db, _) = Build();
        await SeedSubjectAsync(db);
        await sut.ApplyActionAsync(Channel, SubjectTwitchId, "ban", T0);

        ModerationService moderation = new(
            db,
            Substitute.For<Application.Contracts.Twitch.ITwitchModerationApi>(),
            Substitute.For<Application.Contracts.Twitch.ITwitchModeratorsApi>(),
            Substitute.For<NomNomzBot.Domain.Platform.Interfaces.IChannelRegistry>(),
            TimeProvider.System,
            NullLogger<ModerationService>.Instance,
            Substitute.For<NomNomzBot.Domain.Platform.Interfaces.IEventBus>(),
            Substitute.For<IChannelPlatformModerator>(),
            Substitute.For<ILowTrustStatusService>()
        );
        Result<UserModerationContextDto> context = await moderation.GetUserContextAsync(
            Channel.ToString(),
            SubjectTwitchId
        );

        context.IsSuccess.Should().BeTrue(context.ErrorMessage);
        context.Value.History.Should().NotBeNull("the projection feeds the mod panel");
        context.Value.History!.BanCount.Should().Be(1);
        context.Value.Trust.Should().NotBeNull();
        context.Value.Trust!.HeatScore.Should().Be(40m);
    }

    [Fact]
    public async Task Rebuild_reproduces_the_rollup_from_recorded_actions_and_resets_heat()
    {
        (ModerationProjectionService sut, ModerationServiceTestDbContext db, _) = Build();
        await SeedSubjectAsync(db);
        // Live state accrued heat...
        await sut.ApplyActionAsync(Channel, SubjectTwitchId, "ban", T0);
        // ...and the durable record rows exist (one ban + one timeout), next to a ban whose platform is not known.
        foreach (
            (string action, string? platform) in new[]
            {
                ("ban", AuthEnums.Platform.Twitch),
                ("timeout", AuthEnums.Platform.Twitch),
                ("ban", null),
            }
        )
            db.Records.Add(
                new()
                {
                    BroadcasterId = Channel,
                    RecordType = "moderation_action",
                    Data = JsonSerializer.Serialize(
                        new
                        {
                            Action = action,
                            TargetUserId = SubjectTwitchId,
                            Provider = platform,
                        }
                    ),
                    UserId = "mod-1",
                    CreatedAt = T0,
                }
            );
        await db.SaveChangesAsync();

        Result result = await sut.RebuildAsync(Channel);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        UserModerationHistory history = await db.UserModerationHistories.SingleAsync();
        history
            .BanCount.Should()
            .Be(1, "the rebuild counts the RECORDED actions, not the live rollup");
        history.TimeoutCount.Should().Be(1);
        UserTrustScore score = await db.UserTrustScores.SingleAsync();
        score.HeatScore.Should().Be(0m, "heat is transient state and resets on rebuild");
        ((double)score.TrustScore)
            .Should()
            .BeLessThan(CleanScoreAt(T0), "the rebuilt ban+timeout penalties apply");
    }

    [Fact]
    public async Task Rebuild_resolves_a_kick_row_through_its_stored_provider()
    {
        (ModerationProjectionService sut, ModerationServiceTestDbContext db, _) = Build();
        await SeedSubjectAsync(db);
        Guid kickUser = Guid.NewGuid();
        db.Users.Add(
            new()
            {
                Id = kickUser,
                Username = "kicker",
                UsernameNormalized = "kicker",
                DisplayName = "Kicker",
            }
        );
        db.UserIdentities.Add(
            new()
            {
                UserId = kickUser,
                Provider = AuthEnums.Platform.Kick,
                ProviderUserId = "kick-9",
                ProviderUsername = "kicker",
            }
        );
        db.Records.Add(
            new()
            {
                BroadcasterId = Channel,
                RecordType = "moderation_action",
                Data = JsonSerializer.Serialize(
                    new
                    {
                        Action = "ban",
                        TargetUserId = "kick-9",
                        Provider = AuthEnums.Platform.Kick,
                    }
                ),
                UserId = "mod-1",
                CreatedAt = T0,
            }
        );
        await db.SaveChangesAsync();

        Result result = await sut.RebuildAsync(Channel);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        UserModerationHistory history = await db.UserModerationHistories.SingleAsync();
        history.SubjectUserId.Should().Be(kickUser);
        history.BanCount.Should().Be(1);
    }

    // ── The queryable per-action history log (owner punch list 2026-09-08 §3/§12) ──────────────

    /// <summary>
    /// <c>ApplyActionAsync</c> is the single choke point every ban/timeout/unban/warn already funnels
    /// through (ModerationProjectionHandlers) — so it must ALSO append one row to the queryable
    /// <see cref="ModerationHistoryEntry"/> log, carrying the moderator/reason/duration the caller supplied,
    /// not just bump the J.4 rollup counters.
    /// </summary>
    [Fact]
    public async Task ApplyActionAsync_AppendsAModerationHistoryEntry_WithModeratorReasonAndDuration()
    {
        (ModerationProjectionService sut, ModerationServiceTestDbContext db, _) = Build();
        await SeedSubjectAsync(db);

        Result result = await sut.ApplyActionAsync(
            Channel,
            SubjectTwitchId,
            "timeout",
            T0,
            moderatorTwitchUserId: "mod-99",
            moderatorDisplayName: "ModName",
            reason: "spamming links",
            durationSeconds: 600
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        ModerationHistoryEntry entry = await db.ModerationHistoryEntries.SingleAsync();
        entry.BroadcasterId.Should().Be(Channel);
        entry.SubjectUserId.Should().Be(Subject);
        entry.SubjectTwitchUserId.Should().Be(SubjectTwitchId);
        entry.ActionType.Should().Be("timeout");
        entry.ModeratorTwitchUserId.Should().Be("mod-99");
        entry.ModeratorDisplayName.Should().Be("ModName");
        entry.Reason.Should().Be("spamming links");
        entry.DurationSeconds.Should().Be(600);
        entry.OccurredAt.Should().Be(T0);
    }

    /// <summary>
    /// Every action projects its OWN row — the queryable log is the individual events behind the J.4
    /// rollup, never collapsed/deduplicated into the rollup's single running counters.
    /// </summary>
    [Fact]
    public async Task Repeated_actions_each_append_their_own_history_row_not_one_collapsed_row()
    {
        (ModerationProjectionService sut, ModerationServiceTestDbContext db, _) = Build();
        await SeedSubjectAsync(db);

        await sut.ApplyActionAsync(Channel, SubjectTwitchId, "warn", T0, reason: "first warning");
        await sut.ApplyActionAsync(
            Channel,
            SubjectTwitchId,
            "timeout",
            T0.AddMinutes(5),
            durationSeconds: 300
        );
        await sut.ApplyActionAsync(Channel, SubjectTwitchId, "ban", T0.AddMinutes(10));

        List<ModerationHistoryEntry> entries = await db
            .ModerationHistoryEntries.OrderBy(e => e.OccurredAt)
            .ToListAsync();
        entries.Should().HaveCount(3);
        entries.Select(e => e.ActionType).Should().Equal("warn", "timeout", "ban");
        // The rollup still reflects the same three actions — the log is additive, not a replacement.
        UserModerationHistory history = await db.UserModerationHistories.SingleAsync();
        history.WarningCount.Should().Be(1);
        history.TimeoutCount.Should().Be(1);
        history.BanCount.Should().Be(1);
    }

    /// <summary>An unresolvable subject (no local User) projects neither the rollup nor a history row.</summary>
    [Fact]
    public async Task ApplyActionAsync_WritesNoHistoryEntry_ForAnUnresolvedSubject()
    {
        (ModerationProjectionService sut, ModerationServiceTestDbContext db, _) = Build();

        await sut.ApplyActionAsync(Channel, "stranger-nobody-knows", "ban", T0);

        (await db.ModerationHistoryEntries.CountAsync()).Should().Be(0);
    }

    private static WarningSentEvent SentWarning(DateTime at) =>
        new()
        {
            BroadcasterId = Channel,
            OccurredAt = new DateTimeOffset(at),
            UserId = SubjectTwitchId,
            UserDisplayName = "Viewer42",
            UserLogin = "viewer42",
            ModeratorId = "mod-1",
            ModeratorDisplayName = "ModOne",
            Reason = "Too many caps",
            ChatRulesCited = [],
        };

    private static WarningAcknowledgedEvent Acknowledged(DateTime at) =>
        new()
        {
            BroadcasterId = Channel,
            OccurredAt = new DateTimeOffset(at),
            UserId = SubjectTwitchId,
            UserDisplayName = "Viewer42",
            UserLogin = "viewer42",
        };

    [Fact]
    public async Task A_sent_warning_then_an_acknowledgement_marks_the_stored_warning_with_the_time()
    {
        (ModerationProjectionService sut, ModerationServiceTestDbContext db, _) = Build();
        await SeedSubjectAsync(db);

        await new WarningSentProjectionHandler(
            sut,
            Substitute.For<IBotModerationMarks>()
        ).HandleAsync(SentWarning(T0));
        ModerationHistoryEntry beforeAck = await db.ModerationHistoryEntries.SingleAsync();
        beforeAck.AcknowledgedAt.Should().BeNull("a warning starts unacknowledged");

        await new WarningAcknowledgedProjectionHandler(sut).HandleAsync(
            Acknowledged(T0.AddSeconds(40))
        );

        ModerationHistoryEntry stored = await db.ModerationHistoryEntries.SingleAsync();
        stored.ActionType.Should().Be("warn");
        stored.Reason.Should().Be("Too many caps");
        stored.AcknowledgedAt.Should().Be(T0.AddSeconds(40));
        (await db.UserModerationHistories.SingleAsync()).WarningCount.Should().Be(1);
    }

    [Fact]
    public async Task The_viewer_card_shows_when_the_viewer_was_warned_and_when_they_acknowledged()
    {
        (ModerationProjectionService sut, ModerationServiceTestDbContext db, _) = Build();
        await SeedSubjectAsync(db);
        ModerationService moderation = new(
            db,
            Substitute.For<Application.Contracts.Twitch.ITwitchModerationApi>(),
            Substitute.For<Application.Contracts.Twitch.ITwitchModeratorsApi>(),
            Substitute.For<NomNomzBot.Domain.Platform.Interfaces.IChannelRegistry>(),
            TimeProvider.System,
            NullLogger<ModerationService>.Instance,
            Substitute.For<NomNomzBot.Domain.Platform.Interfaces.IEventBus>(),
            Substitute.For<IChannelPlatformModerator>(),
            Substitute.For<ILowTrustStatusService>()
        );

        await new WarningSentProjectionHandler(
            sut,
            Substitute.For<IBotModerationMarks>()
        ).HandleAsync(SentWarning(T0));
        Result<UserModerationContextDto> warned = await moderation.GetUserContextAsync(
            Channel.ToString(),
            SubjectTwitchId
        );
        warned.Value.History!.LastWarningAt.Should().Be(T0);
        warned.Value.History.LastWarningAcknowledgedAt.Should().BeNull();

        await new WarningAcknowledgedProjectionHandler(sut).HandleAsync(
            Acknowledged(T0.AddSeconds(40))
        );
        Result<UserModerationContextDto> acknowledged = await moderation.GetUserContextAsync(
            Channel.ToString(),
            SubjectTwitchId
        );
        acknowledged.Value.History!.LastWarningAt.Should().Be(T0);
        acknowledged.Value.History.LastWarningAcknowledgedAt.Should().Be(T0.AddSeconds(40));
    }

    [Fact]
    public async Task An_acknowledgement_marks_only_the_latest_open_warning()
    {
        (ModerationProjectionService sut, ModerationServiceTestDbContext db, _) = Build();
        await SeedSubjectAsync(db);
        WarningSentProjectionHandler sent = new(sut, Substitute.For<IBotModerationMarks>());
        WarningAcknowledgedProjectionHandler acked = new(sut);

        await sent.HandleAsync(SentWarning(T0));
        await acked.HandleAsync(Acknowledged(T0.AddMinutes(1)));
        await sent.HandleAsync(SentWarning(T0.AddMinutes(10)));
        await acked.HandleAsync(Acknowledged(T0.AddMinutes(11)));

        List<ModerationHistoryEntry> rows = await db
            .ModerationHistoryEntries.OrderBy(e => e.OccurredAt)
            .ToListAsync();
        rows.Should().HaveCount(2, "a matched acknowledgement adds no row of its own");
        rows.Select(r => r.AcknowledgedAt).Should().Equal(T0.AddMinutes(1), T0.AddMinutes(11));
    }

    [Fact]
    public async Task An_acknowledgement_with_no_matching_warning_is_stored_without_crashing()
    {
        (ModerationProjectionService sut, ModerationServiceTestDbContext db, _) = Build();
        await SeedSubjectAsync(db);

        Func<Task> act = () =>
            new WarningAcknowledgedProjectionHandler(sut).HandleAsync(
                Acknowledged(T0.AddSeconds(5))
            );

        await act.Should().NotThrowAsync();
        ModerationHistoryEntry stored = await db.ModerationHistoryEntries.SingleAsync();
        stored.ActionType.Should().Be(ModerationHistoryEntryKinds.WarningAcknowledged);
        stored.SubjectUserId.Should().Be(Subject);
        stored.OccurredAt.Should().Be(T0.AddSeconds(5));
        stored.AcknowledgedAt.Should().Be(T0.AddSeconds(5));
        (await db.UserModerationHistories.CountAsync())
            .Should()
            .Be(0, "an orphan acknowledgement is not a warning and must not bump the rollup");
    }

    [Fact]
    public async Task An_acknowledgement_for_an_unknown_viewer_stores_nothing_and_does_not_crash()
    {
        (ModerationProjectionService sut, ModerationServiceTestDbContext db, _) = Build();

        await new WarningAcknowledgedProjectionHandler(sut).HandleAsync(Acknowledged(T0));

        (await db.ModerationHistoryEntries.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task A_deleted_line_is_counted_once_and_keeps_the_moderator_a_later_report_names()
    {
        (ModerationProjectionService sut, ModerationServiceTestDbContext db, _) = Build();
        await SeedSubjectAsync(db);
        db.ChatMessages.Add(
            new()
            {
                Id = "msg-1",
                BroadcasterId = Channel,
                UserId = SubjectTwitchId,
                Username = "viewer42",
                DisplayName = "Viewer42",
                UserType = "viewer",
                Message = "rude line",
            }
        );
        await db.SaveChangesAsync();

        await sut.ApplyDeletionAsync(Channel, "msg-1", T0);
        await sut.ApplyDeletionAsync(Channel, "msg-1", T0.AddSeconds(1), "9000", "ModAlice");
        await sut.ApplyDeletionAsync(Channel, "msg-1", T0.AddSeconds(2));

        ModerationHistoryEntry stored = await db.ModerationHistoryEntries.SingleAsync();
        stored.ActionType.Should().Be(ModerationHistoryEntryKinds.DeleteMessage);
        stored.ModeratorDisplayName.Should().Be("ModAlice");
        (await db.UserModerationHistories.SingleAsync()).MessagesDeletedCount.Should().Be(1);
    }

    [Fact]
    public async Task A_timeout_the_bot_made_on_its_own_names_no_moderator()
    {
        (ModerationProjectionService sut, ModerationServiceTestDbContext db, _) = Build();
        await SeedSubjectAsync(db);
        BotModerationMarks marks = new(new FakeTimeProvider(new(T0)));
        marks.Mark(SubjectTwitchId, BotModerationActions.Timeout);

        await new UserTimedOutProjectionHandler(sut, marks).HandleAsync(
            new()
            {
                BroadcasterId = Channel,
                OccurredAt = new(T0),
                TargetUserId = SubjectTwitchId,
                TargetDisplayName = "Viewer42",
                ModeratorUserId = "9000",
                ModeratorDisplayName = "Streamer",
                DurationSeconds = 60,
            }
        );

        ModerationHistoryEntry stored = await db.ModerationHistoryEntries.SingleAsync();
        stored.ModeratorDisplayName.Should().BeNull();
        stored.ModeratorTwitchUserId.Should().Be("9000");
    }

    [Fact]
    public async Task A_recorded_filter_hit_leaves_the_heat_of_the_person_as_it_was()
    {
        (ModerationProjectionService sut, ModerationServiceTestDbContext db, _) = Build();
        await SeedSubjectAsync(db);
        await sut.ApplyActionAsync(
            Channel,
            SubjectTwitchId,
            ModerationHistoryEntryKinds.Timeout,
            T0
        );
        decimal before = (await db.UserTrustScores.SingleAsync()).HeatScore;

        await sut.ApplyActionAsync(
            Channel,
            SubjectTwitchId,
            ModerationHistoryEntryKinds.FilterHit,
            T0
        );

        (await db.UserTrustScores.SingleAsync()).HeatScore.Should().Be(before);
        (await db.ModerationHistoryEntries.CountAsync()).Should().Be(2);
    }
}
