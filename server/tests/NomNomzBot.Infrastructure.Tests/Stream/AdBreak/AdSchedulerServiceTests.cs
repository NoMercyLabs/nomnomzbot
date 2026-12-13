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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Stream.AdScheduler;
using NomNomzBot.Domain.Stream.Entities;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Stream.AdBreak;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Stream.AdBreak;

/// <summary>
/// The ad scheduler follows the channel's policy while it is live: it snoozes the next ad while chat is busy,
/// starts one when chat is quiet and the streamer opted in to full mode, holds off after a raid, hype train, gift
/// burst or goal, and stops calling Twitch once Twitch refuses. Every "no call" case sits beside a case that calls.
/// </summary>
public sealed class AdSchedulerServiceTests : IDisposable
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000ad17");
    private static readonly DateTimeOffset LiveSince = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = LiveSince.AddMinutes(30);

    private readonly SqliteConnection _connection;
    private readonly FakeTimeProvider _clock = new(Now);
    private readonly ITwitchAdsApi _ads = Substitute.For<ITwitchAdsApi>();
    private readonly ITwitchTokenResolver _tokens = Substitute.For<ITwitchTokenResolver>();
    private readonly ChannelActivitySignal _signal;
    private readonly ChannelContext _context;
    private readonly AdSchedulerService _sut;

    public AdSchedulerServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        AdSchedulerTestDb.Prepare(_connection, Channel);

        ITwitchHelixClient helix = Substitute.For<ITwitchHelixClient>();
        helix.Ads.Returns(_ads);
        _tokens
            .HasScopeAsync(Channel, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true);
        // The next ad is always two minutes ahead of the fake clock, so a test that moves the clock still has an ad due.
        _ads.GetAdScheduleAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                DateTimeOffset nextAd = _clock.GetUtcNow().AddMinutes(2);
                return Result.Success(
                    new TwitchAdSchedule(
                        3,
                        (int)nextAd.AddMinutes(30).ToUnixTimeSeconds(),
                        (int)nextAd.ToUnixTimeSeconds(),
                        90,
                        (int)nextAd.AddMinutes(-60).ToUnixTimeSeconds(),
                        0
                    )
                );
            });
        _ads.SnoozeNextAdAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                DateTimeOffset nextAd = _clock.GetUtcNow().AddMinutes(7);
                return Result.Success(
                    new TwitchAdSnooze(
                        2,
                        (int)nextAd.AddMinutes(30).ToUnixTimeSeconds(),
                        (int)nextAd.ToUnixTimeSeconds()
                    )
                );
            });
        _ads.StartCommercialAsync(Channel, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(new TwitchCommercial(90, "", 480)));

        ServiceCollection services = new();
        services.AddScoped<IApplicationDbContext>(_ => NewDb());
        services.AddSingleton(helix);
        services.AddSingleton(_tokens);

        _context = new()
        {
            BroadcasterId = Channel,
            TwitchChannelId = "tw-ad17",
            ChannelName = "madeupchannel",
            IsLive = true,
            WentLiveAt = LiveSince,
        };
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.GetLiveChannels().Returns(_ => _context.IsLive ? [_context] : []);

        _signal = new();
        _sut = new(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            registry,
            _signal,
            _clock,
            NullLogger<AdSchedulerService>.Instance
        );
    }

    public void Dispose() => _connection.Dispose();

    private AppDbContext NewDb() => AdSchedulerTestDb.NewDb(_connection);

    private void SeedPolicy(
        AdSchedulerMode mode,
        bool optIn = false,
        int snoozesUsed = 0,
        int maxSnoozes = 3,
        int target = 0
    )
    {
        using AppDbContext db = NewDb();
        db.Add(
            new AdSchedulePolicy
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Channel,
                Mode = mode,
                FullModeOptIn = optIn,
                SnoozesUsed = snoozesUsed,
                SnoozesStreamStart = snoozesUsed > 0 ? LiveSince : null,
                MaxSnoozesPerStream = maxSnoozes,
                TargetAdsPerHour = target,
            }
        );
        db.SaveChanges();
    }

    private AdSchedulePolicy ReadPolicy()
    {
        using AppDbContext db = NewDb();
        return db.Set<AdSchedulePolicy>().AsNoTracking().Single();
    }

    private void BusyChat()
    {
        DateTimeOffset now = _clock.GetUtcNow();
        for (int i = 0; i < 120; i++)
            _signal.RecordChat(Channel, $"viewer-{i % 30}", now.AddSeconds(-170 + i));
    }

    private void QuietChat()
    {
        DateTimeOffset now = _clock.GetUtcNow();
        for (int i = 0; i < 3; i++)
            _signal.RecordChat(Channel, $"viewer-{i}", now.AddSeconds(-120 + i * 30));
    }

    private int SnoozeCalls =>
        _ads.ReceivedCalls()
            .Count(c => c.GetMethodInfo().Name == nameof(ITwitchAdsApi.SnoozeNextAdAsync));

    private int StartCalls =>
        _ads.ReceivedCalls()
            .Count(c => c.GetMethodInfo().Name == nameof(ITwitchAdsApi.StartCommercialAsync));

    [Fact]
    public async Task Busy_chat_snoozes_the_next_ad_and_records_why()
    {
        SeedPolicy(AdSchedulerMode.DelayOnly);
        BusyChat();

        await _sut.ProcessAsync(CancellationToken.None);

        SnoozeCalls.Should().Be(1);
        StartCalls.Should().Be(0);
        AdSchedulePolicy policy = ReadPolicy();
        policy.LastDecision.Should().Be(AdDecisionCodes.Snoozed);
        policy.LastDecisionReason.Should().NotBeNullOrWhiteSpace();
        policy.SnoozesUsed.Should().Be(1);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(3, false)]
    public async Task Busy_chat_snoozes_only_while_the_snooze_limit_allows(
        int snoozesUsed,
        bool snoozes
    )
    {
        SeedPolicy(AdSchedulerMode.DelayOnly, snoozesUsed: snoozesUsed, maxSnoozes: 3);
        BusyChat();

        await _sut.ProcessAsync(CancellationToken.None);

        SnoozeCalls.Should().Be(snoozes ? 1 : 0);
        ReadPolicy()
            .LastDecision.Should()
            .Be(snoozes ? AdDecisionCodes.Snoozed : AdDecisionCodes.BusyLimitReached);
    }

    [Theory]
    [InlineData(AdSchedulerMode.Off, false)]
    [InlineData(AdSchedulerMode.WarnOnly, false)]
    [InlineData(AdSchedulerMode.DelayOnly, true)]
    public async Task Only_delay_and_full_mode_act_on_busy_chat(AdSchedulerMode mode, bool acts)
    {
        SeedPolicy(mode);
        BusyChat();

        await _sut.ProcessAsync(CancellationToken.None);

        SnoozeCalls.Should().Be(acts ? 1 : 0);
    }

    [Fact]
    public async Task Quiet_chat_with_an_ad_due_starts_a_commercial_in_full_mode()
    {
        SeedPolicy(AdSchedulerMode.Full, optIn: true);
        QuietChat();

        await _sut.ProcessAsync(CancellationToken.None);

        await _ads.Received(1).StartCommercialAsync(Channel, 90, Arg.Any<CancellationToken>());
        AdSchedulePolicy policy = ReadPolicy();
        policy.LastDecision.Should().Be(AdDecisionCodes.Started);
        policy.LastDecisionReason.Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData(AdSchedulerMode.Full, true, 1)]
    [InlineData(AdSchedulerMode.Full, false, 0)]
    [InlineData(AdSchedulerMode.DelayOnly, true, 0)]
    public async Task A_commercial_starts_only_in_full_mode_with_the_opt_in(
        AdSchedulerMode mode,
        bool optIn,
        int starts
    )
    {
        SeedPolicy(mode, optIn);
        QuietChat();

        await _sut.ProcessAsync(CancellationToken.None);

        StartCalls.Should().Be(starts);
    }

    [Theory]
    [InlineData(AdHoldOffKind.Raid, 5, 0)]
    [InlineData(AdHoldOffKind.HypeTrain, 5, 0)]
    [InlineData(AdHoldOffKind.SubBurst, 5, 0)]
    [InlineData(AdHoldOffKind.Goal, 5, 0)]
    [InlineData(AdHoldOffKind.Raid, 11, 1)]
    [InlineData(AdHoldOffKind.Goal, 11, 1)]
    public async Task No_commercial_starts_within_the_hold_off_after_a_named_event(
        AdHoldOffKind kind,
        int minutesAgo,
        int starts
    )
    {
        SeedPolicy(AdSchedulerMode.Full, optIn: true);
        QuietChat();
        _signal.RecordEvent(Channel, kind, Now.AddMinutes(-minutesAgo));

        await _sut.ProcessAsync(CancellationToken.None);

        StartCalls.Should().Be(starts);
    }

    [Fact]
    public async Task A_hold_off_delays_the_ad_instead_of_letting_it_run()
    {
        SeedPolicy(AdSchedulerMode.DelayOnly);
        QuietChat();
        _signal.RecordEvent(Channel, AdHoldOffKind.HypeTrain, Now.AddMinutes(-2));

        await _sut.ProcessAsync(CancellationToken.None);

        SnoozeCalls.Should().Be(1);
        StartCalls.Should().Be(0);
        ReadPolicy().LastDecisionReason.Should().Contain("hype");
    }

    [Fact]
    public async Task An_offline_channel_costs_no_ads_call_while_a_live_one_does()
    {
        SeedPolicy(AdSchedulerMode.DelayOnly);
        BusyChat();
        _context.IsLive = false;

        await _sut.ProcessAsync(CancellationToken.None);

        _ads.ReceivedCalls().Should().BeEmpty();

        _context.IsLive = true;
        await _sut.ProcessAsync(CancellationToken.None);

        SnoozeCalls.Should().Be(1);
    }

    /// <summary>Twitch's next ad sits far past the horizon, and the last ad ran <paramref name="lastAdMinutesAgo"/> minutes ago.</summary>
    private void ScheduleAds(int nextAdInMinutes, int lastAdMinutesAgo)
    {
        _ads.GetAdScheduleAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                DateTimeOffset now = _clock.GetUtcNow();
                return Result.Success(
                    new TwitchAdSchedule(
                        3,
                        (int)now.AddMinutes(60).ToUnixTimeSeconds(),
                        (int)now.AddMinutes(nextAdInMinutes).ToUnixTimeSeconds(),
                        90,
                        (int)now.AddMinutes(-lastAdMinutesAgo).ToUnixTimeSeconds(),
                        0
                    )
                );
            });
    }

    [Fact]
    public async Task An_ad_behind_the_target_starts_while_chat_is_quiet()
    {
        SeedPolicy(AdSchedulerMode.Full, optIn: true, target: 2);
        ScheduleAds(nextAdInMinutes: 40, lastAdMinutesAgo: 35);
        QuietChat();

        await _sut.ProcessAsync(CancellationToken.None);

        StartCalls.Should().Be(1);
        SnoozeCalls.Should().Be(0);
        AdSchedulePolicy policy = ReadPolicy();
        policy.LastDecision.Should().Be(AdDecisionCodes.TargetStarted);
        policy.LastDecisionReason.Should().Be("target:2_per_hour");
    }

    [Theory]
    [InlineData(AdSchedulerMode.Full, true, 0, 35, false)]
    [InlineData(AdSchedulerMode.Full, true, 2, 25, false)]
    [InlineData(AdSchedulerMode.Full, true, 2, 35, true)]
    [InlineData(AdSchedulerMode.Full, false, 2, 35, false)]
    [InlineData(AdSchedulerMode.DelayOnly, true, 2, 35, false)]
    [InlineData(AdSchedulerMode.WarnOnly, true, 2, 35, false)]
    public async Task The_target_starts_an_ad_only_when_it_is_on_spaced_and_allowed(
        AdSchedulerMode mode,
        bool optIn,
        int target,
        int lastAdMinutesAgo,
        bool starts
    )
    {
        SeedPolicy(mode, optIn, target: target);
        ScheduleAds(nextAdInMinutes: 40, lastAdMinutesAgo: lastAdMinutesAgo);
        QuietChat();

        await _sut.ProcessAsync(CancellationToken.None);

        StartCalls.Should().Be(starts ? 1 : 0);
    }

    [Fact]
    public async Task Busy_chat_or_a_hold_off_keeps_the_target_from_starting_an_ad()
    {
        SeedPolicy(AdSchedulerMode.Full, optIn: true, target: 2);
        ScheduleAds(nextAdInMinutes: 40, lastAdMinutesAgo: 35);
        BusyChat();

        await _sut.ProcessAsync(CancellationToken.None);

        StartCalls.Should().Be(0);

        _clock.Advance(TimeSpan.FromSeconds(31));
        _signal.RecordEvent(Channel, AdHoldOffKind.Raid, _clock.GetUtcNow().AddMinutes(-2));
        QuietChat();
        await _sut.ProcessAsync(CancellationToken.None);

        StartCalls.Should().Be(0);

        _clock.Advance(TimeSpan.FromMinutes(11));
        QuietChat();
        await _sut.ProcessAsync(CancellationToken.None);

        StartCalls.Should().Be(1);
    }

    [Fact]
    public async Task The_target_runs_only_while_the_channel_is_live_and_then_waits_out_the_cooldown()
    {
        SeedPolicy(AdSchedulerMode.Full, optIn: true, target: 2);
        ScheduleAds(nextAdInMinutes: 40, lastAdMinutesAgo: 35);
        QuietChat();
        _context.IsLive = false;

        await _sut.ProcessAsync(CancellationToken.None);

        _ads.ReceivedCalls().Should().BeEmpty();

        _context.IsLive = true;
        await _sut.ProcessAsync(CancellationToken.None);
        StartCalls.Should().Be(1);

        _clock.Advance(TimeSpan.FromSeconds(45));
        QuietChat();
        await _sut.ProcessAsync(CancellationToken.None);

        StartCalls.Should().Be(1);
    }

    [Fact]
    public async Task A_refused_snooze_stops_the_retries_and_shows_the_error()
    {
        SeedPolicy(AdSchedulerMode.DelayOnly);
        BusyChat();
        _ads.SnoozeNextAdAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(Result.Failure<TwitchAdSnooze>("no scope", TwitchErrorCodes.MissingScope));

        await _sut.ProcessAsync(CancellationToken.None);
        _clock.Advance(TimeSpan.FromMinutes(1));
        BusyChat();
        await _sut.ProcessAsync(CancellationToken.None);
        _clock.Advance(TimeSpan.FromHours(2));
        await _sut.ProcessAsync(CancellationToken.None);

        SnoozeCalls.Should().Be(1);
        AdSchedulePolicy policy = ReadPolicy();
        policy.LastError.Should().Be(TwitchErrorCodes.MissingScope);
        policy.LastErrorAt.Should().NotBeNull();
        policy.ErrorBlocked.Should().BeTrue();
    }

    [Fact]
    public async Task A_temporary_refusal_backs_off_and_then_tries_again()
    {
        SeedPolicy(AdSchedulerMode.DelayOnly);
        BusyChat();
        _ads.SnoozeNextAdAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(Result.Failure<TwitchAdSnooze>("slow down", TwitchErrorCodes.RateLimited));

        await _sut.ProcessAsync(CancellationToken.None);
        _clock.Advance(TimeSpan.FromSeconds(30));
        await _sut.ProcessAsync(CancellationToken.None);
        SnoozeCalls.Should().Be(1);
        ReadPolicy().ErrorBlocked.Should().BeFalse();

        _clock.Advance(TimeSpan.FromMinutes(11));
        BusyChat();
        await _sut.ProcessAsync(CancellationToken.None);

        SnoozeCalls.Should().Be(2);
    }
}
