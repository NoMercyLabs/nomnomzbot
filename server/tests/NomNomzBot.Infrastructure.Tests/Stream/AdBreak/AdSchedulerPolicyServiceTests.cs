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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.AdScheduler;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Stream.AdScheduler;
using NomNomzBot.Domain.Stream.Entities;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Stream.AdBreak;

namespace NomNomzBot.Infrastructure.Tests.Stream.AdBreak;

/// <summary>
/// The policy the streamer saves: off until chosen, full mode only with an explicit opt-in, values in range, and a
/// platform without ad control says so. Also the rolling chat signal that the evaluator and the dashboard share.
/// </summary>
public sealed class AdSchedulerPolicyServiceTests : IDisposable
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000ad18");
    private readonly SqliteConnection _connection;
    private readonly FakeTimeProvider _clock = new(new(2026, 12, 13, 12, 30, 0, TimeSpan.Zero));
    private readonly ChannelActivitySignal _signal = new();

    public AdSchedulerPolicyServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        AdSchedulerTestDb.Prepare(_connection, Channel);
    }

    public void Dispose() => _connection.Dispose();

    private AppDbContext NewDb() => AdSchedulerTestDb.NewDb(_connection);

    private AdSchedulerPolicyService Service(AppDbContext db) => new(db, _signal, _clock);

    private static AdSchedulerSettingsDto Settings(
        AdSchedulerMode mode,
        bool optIn = false,
        int busy = 20,
        int quiet = 5,
        int target = 0
    ) => new(mode, optIn, busy, quiet, 10, 3, target, true, true, true, true);

    [Fact]
    public async Task A_channel_with_no_row_is_off_with_the_default_values()
    {
        await using AppDbContext db = NewDb();

        AdSchedulerStatusDto status = await Service(db).GetAsync(Channel, CancellationToken.None);

        status.Settings.Mode.Should().Be(AdSchedulerMode.Off);
        status.Settings.FullModeOptIn.Should().BeFalse();
        status
            .Settings.BusyMessagesPerMinute.Should()
            .Be(AdSchedulerDefaults.BusyMessagesPerMinute);
        status.Settings.HoldOffMinutes.Should().Be(AdSchedulerDefaults.HoldOffMinutes);
        status.LastDecision.Should().BeNull();
    }

    [Fact]
    public async Task Full_mode_is_refused_without_the_opt_in_and_saved_with_it()
    {
        await using AppDbContext db = NewDb();
        AdSchedulerPolicyService sut = Service(db);

        Result<AdSchedulerStatusDto> refused = await sut.UpdateAsync(
            Channel,
            Settings(AdSchedulerMode.Full, optIn: false),
            CancellationToken.None
        );
        refused.IsFailure.Should().BeTrue();
        refused.ErrorCode.Should().Be(AdSchedulerErrorCodes.FullModeNeedsOptIn);
        (await db.Set<AdSchedulePolicy>().CountAsync()).Should().Be(0);

        Result<AdSchedulerStatusDto> saved = await sut.UpdateAsync(
            Channel,
            Settings(AdSchedulerMode.Full, optIn: true),
            CancellationToken.None
        );
        saved.IsSuccess.Should().BeTrue();
        AdSchedulePolicy row = await db.Set<AdSchedulePolicy>().AsNoTracking().SingleAsync();
        row.Mode.Should().Be(AdSchedulerMode.Full);
        row.FullModeOptIn.Should().BeTrue();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(AdSchedulerDefaults.MaxTargetAdsPerHour + 1)]
    public async Task The_ad_target_must_stay_within_its_bounds(int target)
    {
        await using AppDbContext db = NewDb();

        Result<AdSchedulerStatusDto> result = await Service(db)
            .UpdateAsync(
                Channel,
                Settings(AdSchedulerMode.DelayOnly, target: target),
                CancellationToken.None
            );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(AdSchedulerErrorCodes.OutOfRange);
        (await db.Set<AdSchedulePolicy>().CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task A_valid_ad_target_is_saved_and_read_back()
    {
        await using AppDbContext db = NewDb();

        Result<AdSchedulerStatusDto> saved = await Service(db)
            .UpdateAsync(
                Channel,
                Settings(AdSchedulerMode.DelayOnly, target: 3),
                CancellationToken.None
            );

        saved.IsSuccess.Should().BeTrue();
        saved.Value.Settings.TargetAdsPerHour.Should().Be(3);
        (await db.Set<AdSchedulePolicy>().AsNoTracking().SingleAsync())
            .TargetAdsPerHour.Should()
            .Be(3);
    }

    [Theory]
    [InlineData(5, 20)]
    [InlineData(0, 20)]
    [InlineData(20, 20)]
    public async Task A_quiet_limit_must_sit_below_the_busy_limit(int busy, int quiet)
    {
        await using AppDbContext db = NewDb();

        Result<AdSchedulerStatusDto> result = await Service(db)
            .UpdateAsync(
                Channel,
                Settings(AdSchedulerMode.DelayOnly, busy: busy, quiet: quiet),
                CancellationToken.None
            );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(AdSchedulerErrorCodes.OutOfRange);
    }

    [Fact]
    public async Task Saving_the_policy_clears_a_blocking_error()
    {
        await using AppDbContext db = NewDb();
        db.Add(
            new AdSchedulePolicy
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Channel,
                Mode = AdSchedulerMode.DelayOnly,
                LastError = "missing_scope",
                LastErrorAt = _clock.GetUtcNow(),
                ErrorBlocked = true,
            }
        );
        await db.SaveChangesAsync();

        await Service(db)
            .UpdateAsync(Channel, Settings(AdSchedulerMode.DelayOnly), CancellationToken.None);

        AdSchedulePolicy row = await db.Set<AdSchedulePolicy>().AsNoTracking().SingleAsync();
        row.ErrorBlocked.Should().BeFalse();
        row.LastError.Should().BeNull();
    }

    [Fact]
    public async Task The_status_lists_every_platform_and_says_which_has_no_ad_control()
    {
        await using AppDbContext db = NewDb();

        AdSchedulerStatusDto status = await Service(db).GetAsync(Channel, CancellationToken.None);

        status
            .Platforms.Single(p => p.Platform == AuthEnums.Platform.Twitch)
            .Supported.Should()
            .BeTrue();
        status
            .Platforms.Where(p => p.Platform != AuthEnums.Platform.Twitch)
            .Should()
            .OnlyContain(p => !p.Supported)
            .And.HaveCountGreaterThanOrEqualTo(3);
        AdControlSupport.IsSupported(AuthEnums.Platform.Kick).Should().BeFalse();
        AdControlSupport.IsSupported(AuthEnums.Platform.Twitch).Should().BeTrue();
    }

    [Fact]
    public void The_chat_signal_reports_the_rate_unique_chatters_and_the_recent_average()
    {
        DateTimeOffset now = _clock.GetUtcNow();
        for (int i = 0; i < 30; i++)
            _signal.RecordChat(Channel, $"viewer-{i % 10}", now.AddSeconds(-170 + i * 5));
        _signal.RecordChat(Channel, "viewer-old", now.AddMinutes(-20));

        ChannelActivitySnapshot snapshot = _signal.GetSnapshot(Channel, now);

        snapshot.MessagesPerMinute.Should().BeApproximately(10, 0.01);
        snapshot.UniqueChatters.Should().Be(10);
        snapshot.BaselineMessagesPerMinute.Should().BeGreaterThan(0);

        ChannelActivitySnapshot other = _signal.GetSnapshot(Guid.NewGuid(), now);
        other.MessagesPerMinute.Should().Be(0);
        other.UniqueChatters.Should().Be(0);
    }

    [Fact]
    public async Task The_status_names_a_next_ad_only_until_its_time_has_passed()
    {
        await using AppDbContext db = NewDb();
        DateTimeOffset nextAd = _clock.GetUtcNow().AddMinutes(5);
        _signal.RecordNextAd(Channel, nextAd);

        (await Service(db).GetAsync(Channel, CancellationToken.None)).NextAdAt.Should().Be(nextAd);

        _clock.Advance(TimeSpan.FromMinutes(6));

        (await Service(db).GetAsync(Channel, CancellationToken.None)).NextAdAt.Should().BeNull();
    }

    [Fact]
    public void The_signal_remembers_the_latest_event_of_each_kind()
    {
        DateTimeOffset now = _clock.GetUtcNow();
        _signal.RecordEvent(Channel, AdHoldOffKind.Raid, now.AddMinutes(-9));
        _signal.RecordEvent(Channel, AdHoldOffKind.Raid, now.AddMinutes(-3));

        ChannelActivitySnapshot snapshot = _signal.GetSnapshot(Channel, now);

        snapshot.LastEvents[AdHoldOffKind.Raid].Should().Be(now.AddMinutes(-3));
        snapshot.LastEvents.Should().NotContainKey(AdHoldOffKind.Goal);
    }
}
