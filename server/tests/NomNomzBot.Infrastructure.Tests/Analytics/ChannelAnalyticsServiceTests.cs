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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Analytics;
using NomNomzBot.Domain.Analytics.Entities;
using NomNomzBot.Infrastructure.Services.Analytics;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Tests.Analytics;

/// <summary>
/// Proves the per-channel analytics reads (analytics.md §3.3): the daily series returns the in-range rows ordered;
/// the summary sums the window and computes deltas vs the preceding equal window; top-viewers ranks by the chosen
/// metric and excludes analytics-opted-out viewers; an inverted range is rejected.
/// </summary>
public sealed class ChannelAnalyticsServiceTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-000000001001");
    private static readonly Guid ViewerA = Guid.Parse("0192a000-0000-7000-8000-00000000aaaa");
    private static readonly Guid ViewerB = Guid.Parse("0192a000-0000-7000-8000-00000000bbbb");

    private static (ChannelAnalyticsService Sut, AuthDbContext Db) Build(TimeProvider? clock = null)
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        return (new(db, clock ?? TimeProvider.System), db);
    }

    private static async Task SeedDailyAsync(AuthDbContext db, DateOnly date, long messages)
    {
        db.ChannelAnalyticsDailies.Add(
            new()
            {
                BroadcasterId = Channel,
                ActivityDate = date,
                TotalMessages = messages,
            }
        );
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task GetDailySeries_returns_the_in_range_rows_ordered()
    {
        (ChannelAnalyticsService sut, AuthDbContext db) = Build();
        await SeedDailyAsync(db, new(2026, 6, 22), 30);
        await SeedDailyAsync(db, new(2026, 6, 20), 10);
        await SeedDailyAsync(db, new(2026, 6, 21), 20);

        IReadOnlyList<ChannelAnalyticsDailyDto> series = (
            await sut.GetDailySeriesAsync(Channel, new(2026, 6, 20), new(2026, 6, 22))
        ).Value;

        series.Select(s => s.TotalMessages).Should().Equal(10, 20, 30);
    }

    [Fact]
    public async Task GetSummary_sums_the_window_and_computes_deltas_vs_the_preceding_window()
    {
        (ChannelAnalyticsService sut, AuthDbContext db) = Build();
        // Current window 6/20–6/22 = 60; preceding equal window 6/17–6/19 = 10.
        await SeedDailyAsync(db, new(2026, 6, 20), 10);
        await SeedDailyAsync(db, new(2026, 6, 21), 20);
        await SeedDailyAsync(db, new(2026, 6, 22), 30);
        await SeedDailyAsync(db, new(2026, 6, 18), 10);

        ChannelAnalyticsSummaryDto summary = (
            await sut.GetSummaryAsync(Channel, new(2026, 6, 20), new(2026, 6, 22))
        ).Value;

        summary.TotalMessages.Should().Be(60);
        summary.Deltas.MessagesPct.Should().Be(500); // (60-10)/10*100
    }

    [Fact]
    public async Task GetTopViewers_ranks_by_metric_and_excludes_opted_out_viewers()
    {
        (ChannelAnalyticsService sut, AuthDbContext db) = Build();
        db.ViewerEngagementDailies.AddRange(
            new ViewerEngagementDaily
            {
                BroadcasterId = Channel,
                ViewerUserId = ViewerA,
                ActivityDate = new(2026, 6, 21),
                MessageCount = 50,
            },
            new ViewerEngagementDaily
            {
                BroadcasterId = Channel,
                ViewerUserId = ViewerB,
                ActivityDate = new(2026, 6, 21),
                MessageCount = 100,
            }
        );
        db.ViewerProfiles.Add(
            new()
            {
                BroadcasterId = Channel,
                ViewerUserId = ViewerB,
                ViewerTwitchUserId = "b",
                IsAnalyticsOptedOut = true,
            }
        );
        await db.SaveChangesAsync();

        IReadOnlyList<TopViewerDto> top = (
            await sut.GetTopViewersAsync(
                Channel,
                TopViewerMetric.Messages,
                new(2026, 6, 20),
                new(2026, 6, 22),
                10
            )
        ).Value;

        top.Should().ContainSingle();
        top[0].ViewerUserId.Should().Be(ViewerA);
        top[0].MetricValue.Should().Be(50);
    }

    [Fact]
    public async Task GetTopViewers_names_a_viewer_without_a_stored_name_from_the_user_row()
    {
        (ChannelAnalyticsService sut, AuthDbContext db) = Build();
        db.ViewerEngagementDailies.Add(
            new()
            {
                BroadcasterId = Channel,
                ViewerUserId = ViewerA,
                ActivityDate = new(2026, 6, 21),
                MessageCount = 50,
            }
        );
        db.Users.Add(
            new()
            {
                Id = ViewerA,
                TwitchUserId = "a",
                Username = "viewer_a",
                UsernameNormalized = "viewer_a",
                DisplayName = "Viewer_A",
            }
        );
        await db.SaveChangesAsync();

        IReadOnlyList<TopViewerDto> top = (
            await sut.GetTopViewersAsync(
                Channel,
                TopViewerMetric.Messages,
                new(2026, 6, 20),
                new(2026, 6, 22),
                10
            )
        ).Value;

        top.Select(viewer => viewer.DisplayName).Should().Equal("Viewer_A");
    }

    [Fact]
    public async Task An_inverted_range_is_rejected()
    {
        (ChannelAnalyticsService sut, _) = Build();

        Result<IReadOnlyList<ChannelAnalyticsDailyDto>> result = await sut.GetDailySeriesAsync(
            Channel,
            new(2026, 6, 22),
            new(2026, 6, 20)
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");
    }

    // ── Platform breakdown (D1 — one channel, many platform connections) ─────

    [Fact]
    public async Task GetPlatformSummary_splits_messages_chatters_follows_subs_and_bits_by_provider()
    {
        (ChannelAnalyticsService sut, AuthDbContext db) = Build();
        DateTimeOffset day = new(2026, 6, 21, 12, 0, 0, TimeSpan.Zero);

        // Twitch: 2 messages from 1 chatter, 1 follow, 1 sub, 100 bits.
        db.ChatMessages.AddRange(
            ChatMessageOnProvider("t-1", "twitch", "viewer-a", day),
            ChatMessageOnProvider("t-2", "twitch", "viewer-a", day.AddMinutes(1))
        );
        db.ChannelEvents.AddRange(
            EventRowWithProvider("e-follow-tw", "channel.follow", "twitch", day),
            EventRowWithProvider("e-sub-tw", "channel.subscribe", "twitch", day),
            EventRowWithProvider("e-cheer-tw", "channel.cheer", "twitch", day, bits: 100)
        );

        // Kick: 1 message from 1 (different) chatter, 1 follow, a gift of 50 Kicks, which are not bits.
        db.ChatMessages.Add(ChatMessageOnProvider("k-1", "kick", "viewer-b", day));
        db.ChannelEvents.AddRange(
            EventRowWithProvider("e-follow-kick", "channel.follow", "kick", day),
            EventRowWithProvider("e-cheer-kick", "channel.cheer", "kick", day, bits: 50)
        );
        await db.SaveChangesAsync();

        IReadOnlyList<ChannelAnalyticsPlatformSummaryDto> breakdown = (
            await sut.GetPlatformSummaryAsync(Channel, new(2026, 6, 21), new(2026, 6, 21))
        ).Value;

        breakdown.Should().HaveCount(2, "only providers with real activity in range appear");
        ChannelAnalyticsPlatformSummaryDto twitch = breakdown.Single(d => d.Provider == "twitch");
        twitch.TotalMessages.Should().Be(2);
        twitch.UniqueChatters.Should().Be(1);
        twitch.NewFollowers.Should().Be(1);
        twitch.NewSubscribers.Should().Be(1);
        twitch.BitsCheered.Should().Be(100);

        ChannelAnalyticsPlatformSummaryDto kick = breakdown.Single(d => d.Provider == "kick");
        kick.TotalMessages.Should().Be(1);
        kick.UniqueChatters.Should().Be(1);
        kick.NewFollowers.Should().Be(1);
        kick.NewSubscribers.Should().Be(0);
        kick.BitsCheered.Should().Be(0);
    }

    [Fact]
    public async Task GetPlatformSummary_never_lists_a_platform_with_no_activity_in_range()
    {
        (ChannelAnalyticsService sut, AuthDbContext db) = Build();
        db.ChatMessages.Add(
            ChatMessageOnProvider(
                "t-1",
                "twitch",
                "viewer-a",
                new(2026, 6, 21, 12, 0, 0, TimeSpan.Zero)
            )
        );
        await db.SaveChangesAsync();

        IReadOnlyList<ChannelAnalyticsPlatformSummaryDto> breakdown = (
            await sut.GetPlatformSummaryAsync(Channel, new(2026, 6, 21), new(2026, 6, 21))
        ).Value;

        breakdown.Should().ContainSingle();
        breakdown[0].Provider.Should().Be("twitch");
    }

    // ── Chat hours ("when chat is busy") ─────────────────────────────────────

    private static async Task<Guid> SeedChannelWithZoneAsync(AuthDbContext db, string? zone)
    {
        Guid ownerId = Guid.NewGuid();
        db.Users.Add(
            new()
            {
                Id = ownerId,
                Username = "streamer",
                UsernameNormalized = "streamer",
                DisplayName = "streamer",
                Timezone = zone,
            }
        );
        db.Channels.Add(
            new()
            {
                Id = Channel,
                OwnerUserId = ownerId,
                Name = "streamer",
                NameNormalized = "streamer",
            }
        );
        await db.SaveChangesAsync();
        return ownerId;
    }

    [Fact]
    public async Task GetChatHours_buckets_in_the_channel_zone_across_midnight_and_skips_out_of_range()
    {
        (ChannelAnalyticsService sut, AuthDbContext db) = Build();
        await SeedChannelWithZoneAsync(db, "Europe/Amsterdam"); // CEST = UTC+2 in June

        // Sat 2026-06-20 22:30 UTC = Sun 2026-06-21 00:30 local: crosses midnight into Sunday hour 0.
        // Sun 2026-06-21 22:10 UTC = Mon 2026-06-22 00:10 local: Monday hour 0, but local 06-22 is out of range.
        // Sat 2026-06-20 21:59 UTC = Sat 23:59 local: before the range (local 06-20).
        // Sun 2026-06-21 10:15 UTC = Sun 12:15 local, twice from viewer-a and once from viewer-b.
        db.ChatMessages.AddRange(
            ChatMessageOnProvider(
                "m1",
                "twitch",
                "viewer-a",
                new(2026, 6, 20, 22, 30, 0, TimeSpan.Zero)
            ),
            ChatMessageOnProvider(
                "m2",
                "twitch",
                "viewer-b",
                new(2026, 6, 21, 22, 10, 0, TimeSpan.Zero)
            ),
            ChatMessageOnProvider(
                "m3",
                "twitch",
                "viewer-a",
                new(2026, 6, 20, 21, 59, 0, TimeSpan.Zero)
            ),
            ChatMessageOnProvider(
                "m4",
                "twitch",
                "viewer-a",
                new(2026, 6, 21, 10, 15, 0, TimeSpan.Zero)
            ),
            ChatMessageOnProvider(
                "m5",
                "kick",
                "viewer-a",
                new(2026, 6, 21, 10, 45, 0, TimeSpan.Zero)
            ),
            ChatMessageOnProvider(
                "m6",
                "twitch",
                "viewer-b",
                new(2026, 6, 21, 10, 50, 0, TimeSpan.Zero)
            )
        );
        await db.SaveChangesAsync();

        ChannelChatHoursDto grid = (
            await sut.GetChatHoursAsync(Channel, new(2026, 6, 21), new(2026, 6, 21))
        ).Value;

        grid.TimeZone.Should().Be("Europe/Amsterdam");
        grid.Cells.Should()
            .BeEquivalentTo(
                new[]
                {
                    new ChatHourCellDto(0, 0, 1, 1), // Sunday 00:xx local
                    new ChatHourCellDto(0, 12, 3, 2), // Sunday 12:xx local
                }
            );
    }

    [Fact]
    public async Task GetChatHours_uses_utc_and_says_so_when_the_channel_has_no_zone()
    {
        (ChannelAnalyticsService sut, AuthDbContext db) = Build();
        await SeedChannelWithZoneAsync(db, null);
        db.ChatMessages.Add(
            ChatMessageOnProvider(
                "m1",
                "twitch",
                "viewer-a",
                new(2026, 6, 21, 22, 30, 0, TimeSpan.Zero)
            )
        );
        await db.SaveChangesAsync();

        ChannelChatHoursDto grid = (
            await sut.GetChatHoursAsync(Channel, new(2026, 6, 21), new(2026, 6, 21))
        ).Value;

        grid.TimeZone.Should().Be("UTC");
        grid.Cells.Should().BeEquivalentTo(new[] { new ChatHourCellDto(0, 22, 1, 1) });
    }

    [Fact]
    public async Task GetChatHours_keeps_a_half_hour_zone_in_the_right_local_hour()
    {
        (ChannelAnalyticsService sut, AuthDbContext db) = Build();
        await SeedChannelWithZoneAsync(db, "Asia/Kolkata"); // UTC+5:30
        // 18:20 UTC = 23:50 local; 18:40 UTC = 00:10 next local day.
        db.ChatMessages.AddRange(
            ChatMessageOnProvider(
                "m1",
                "twitch",
                "viewer-a",
                new(2026, 6, 21, 18, 20, 0, TimeSpan.Zero)
            ),
            ChatMessageOnProvider(
                "m2",
                "twitch",
                "viewer-a",
                new(2026, 6, 21, 18, 40, 0, TimeSpan.Zero)
            )
        );
        await db.SaveChangesAsync();

        ChannelChatHoursDto grid = (
            await sut.GetChatHoursAsync(Channel, new(2026, 6, 21), new(2026, 6, 22))
        ).Value;

        grid.Cells.Should()
            .BeEquivalentTo(
                new[] { new ChatHourCellDto(0, 23, 1, 1), new ChatHourCellDto(1, 0, 1, 1) }
            );
    }

    [Fact]
    public async Task GetChatHours_rejects_an_inverted_range()
    {
        (ChannelAnalyticsService sut, _) = Build();

        Result<ChannelChatHoursDto> result = await sut.GetChatHoursAsync(
            Channel,
            new(2026, 6, 22),
            new(2026, 6, 20)
        );

        result.ErrorCode.Should().Be("VALIDATION_FAILED");
    }

    // ── Monthly chatters ─────────────────────────────────────────────────────

    private static ChannelChatterDay ChatterDay(int dayOfJune, string hash, bool chatted)
    {
        DateTime seenAt = new(2026, 6, dayOfJune, 12, 0, 0, DateTimeKind.Utc);
        return new()
        {
            BroadcasterId = Channel,
            ActivityDate = new(2026, 6, dayOfJune),
            ChatterHash = hash,
            Chatted = chatted,
            FirstSeenAt = seenAt,
            LastSeenAt = seenAt,
        };
    }

    [Theory]
    [MemberData(nameof(RealSchemaStore.Providers), MemberType = typeof(RealSchemaStore))]
    public async Task GetMonthlyChatters_counts_a_person_who_chats_on_ten_days_once(string provider)
    {
        await using RealSchemaStore store = await RealSchemaStore.OpenAsync(provider);
        for (int day = 1; day <= 10; day++)
            store.Db.ChannelChatterDays.Add(ChatterDay(day, "regular", chatted: true));
        store.Db.ChannelChatterDays.Add(ChatterDay(3, "only-present", chatted: false));
        await store.Db.SaveChangesAsync();
        ChannelAnalyticsService sut = new(store.Db, TimeProvider.System);

        Result<IReadOnlyList<ChannelMonthlyChattersDto>> months = await sut.GetMonthlyChattersAsync(
            Channel,
            new(2026, 6, 1),
            new(2026, 6, 30)
        );

        months.Value.Should().Equal(new ChannelMonthlyChattersDto(new(2026, 6, 1), 1));
    }

    // ── Top commands ─────────────────────────────────────────────────────────

    private static NomNomzBot.Domain.Commands.Entities.CommandUsage Usage(
        string name,
        Guid viewer,
        DateTimeOffset at,
        bool worked = true
    ) =>
        new()
        {
            BroadcasterId = Channel,
            CommandNameSnapshot = name,
            ViewerProfileId = Guid.NewGuid(),
            ViewerUserId = viewer,
            WasSuccessful = worked,
            CreatedAt = at.UtcDateTime,
        };

    [Fact]
    public async Task GetTopCommands_ranks_by_runs_with_distinct_users_and_failures_in_the_channel_zone()
    {
        (ChannelAnalyticsService sut, AuthDbContext db) = Build();
        Guid owner = await SeedChannelWithZoneAsync(db, "Europe/Amsterdam"); // CEST = UTC+2 in June

        DateTimeOffset noon = new(2026, 6, 21, 10, 0, 0, TimeSpan.Zero);
        db.CommandUsages.AddRange(
            // The streamer's own runs are not what viewers like.
            Usage("so", owner, noon),
            Usage("so", owner, noon),
            Usage("so", owner, noon),
            Usage("so", owner, noon),
            Usage("sr", ViewerA, noon),
            Usage("sr", ViewerA, noon),
            Usage("sr", ViewerB, noon),
            Usage("sr", ViewerB, noon, worked: false),
            Usage("lurk", ViewerA, noon),
            // Sat 2026-06-20 22:30 UTC = Sun 00:30 local: inside the local range.
            Usage("lurk", ViewerB, new(2026, 6, 20, 22, 30, 0, TimeSpan.Zero)),
            // Sat 2026-06-20 21:59 UTC = Sat 23:59 local: before the range.
            Usage("hug", ViewerA, new(2026, 6, 20, 21, 59, 0, TimeSpan.Zero))
        );
        db.CommandUsages.Add(
            new()
            {
                BroadcasterId = Guid.NewGuid(),
                CommandNameSnapshot = "other-channel",
                ViewerProfileId = Guid.NewGuid(),
                ViewerUserId = ViewerA,
                WasSuccessful = true,
                CreatedAt = noon.UtcDateTime,
            }
        );
        await db.SaveChangesAsync();

        IReadOnlyList<TopCommandDto> top = (
            await sut.GetTopCommandsAsync(Channel, new(2026, 6, 21), new(2026, 6, 21), 10)
        ).Value;

        top.Should().Equal(new TopCommandDto("sr", 3, 2, 1), new TopCommandDto("lurk", 2, 2, 0));
    }

    [Fact]
    public async Task GetTopCommands_keeps_only_the_requested_count()
    {
        (ChannelAnalyticsService sut, AuthDbContext db) = Build();
        DateTimeOffset noon = new(2026, 6, 21, 10, 0, 0, TimeSpan.Zero);
        db.CommandUsages.AddRange(
            Usage("sr", ViewerA, noon),
            Usage("sr", ViewerB, noon),
            Usage("lurk", ViewerA, noon)
        );
        await db.SaveChangesAsync();

        IReadOnlyList<TopCommandDto> top = (
            await sut.GetTopCommandsAsync(Channel, new(2026, 6, 21), new(2026, 6, 21), 1)
        ).Value;

        top.Select(c => c.Name).Should().Equal("sr");
    }

    [Fact]
    public async Task GetTopCommands_rejects_an_inverted_range()
    {
        (ChannelAnalyticsService sut, _) = Build();

        Result<IReadOnlyList<TopCommandDto>> result = await sut.GetTopCommandsAsync(
            Channel,
            new(2026, 6, 22),
            new(2026, 6, 20),
            10
        );

        result.ErrorCode.Should().Be("VALIDATION_FAILED");
    }

    private static NomNomzBot.Domain.Chat.Entities.ChatMessage ChatMessageOnProvider(
        string id,
        string provider,
        string userId,
        DateTimeOffset at
    ) =>
        new()
        {
            Id = id,
            BroadcasterId = Channel,
            Provider = provider,
            UserId = userId,
            Username = userId,
            DisplayName = userId,
            UserType = "viewer",
            Message = "hi",
            CreatedAt = at.UtcDateTime,
        };

    private static NomNomzBot.Domain.Identity.Entities.ChannelEvent EventRowWithProvider(
        string id,
        string type,
        string provider,
        DateTimeOffset at,
        int? bits = null
    ) =>
        new()
        {
            Id = id,
            ChannelId = Channel,
            Type = type,
            CreatedAt = at.UtcDateTime,
            Data = bits switch
            {
                { } b => $$"""{"provider":"{{provider}}","bits":{{b}}}""",
                _ => $$"""{"provider":"{{provider}}"}""",
            },
        };

    // ── Per-stream views ("stream by stream, not all-time") ──────────────────

    private static readonly DateTimeOffset StreamStart = new(2026, 7, 15, 18, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset StreamEnd = new(2026, 7, 15, 21, 0, 0, TimeSpan.Zero);

    private static NomNomzBot.Domain.Stream.Entities.Stream StreamRow(
        string id,
        DateTimeOffset? started,
        DateTimeOffset? ended,
        int? peak = null
    ) =>
        new()
        {
            Id = id,
            ChannelId = Channel,
            Title = $"stream {id}",
            GameName = "Just Chatting",
            StartedAt = started,
            EndedAt = ended,
            PeakViewers = peak,
        };

    [Fact]
    public async Task ListStreams_returns_newest_first_with_duration_and_peak()
    {
        (ChannelAnalyticsService sut, AuthDbContext db) = Build();
        db.Streams.AddRange(
            StreamRow("s-old", StreamStart.AddDays(-2), StreamStart.AddDays(-2).AddHours(1), 5),
            StreamRow("s-new", StreamStart, StreamEnd, peak: 42),
            StreamRow("s-live", StreamStart.AddDays(1), ended: null, peak: 12)
        );
        await db.SaveChangesAsync();

        PagedList<StreamListItemDto> page = (await sut.ListStreamsAsync(Channel, new())).Value;

        page.TotalCount.Should().Be(3);
        page.Items.Select(s => s.StreamId).Should().Equal("s-live", "s-new", "s-old");
        StreamListItemDto ended = page.Items.Single(s => s.StreamId == "s-new");
        ended.DurationSeconds.Should().Be(3 * 3600);
        ended.PeakViewers.Should().Be(42);
        page.Items.Single(s => s.StreamId == "s-live")
            .DurationSeconds.Should()
            .BeNull("a live stream has no duration yet");
    }

    [Fact]
    public async Task ListStreams_gives_no_duration_to_a_row_longer_than_Twitch_allows_one_stream_to_run()
    {
        (ChannelAnalyticsService sut, AuthDbContext db) = Build();
        db.Streams.AddRange(
            StreamRow("s-stale", StreamStart, StreamStart.AddDays(30), 5),
            StreamRow("s-long", StreamStart.AddDays(-40), StreamStart.AddDays(-40).AddHours(47), 5)
        );
        await db.SaveChangesAsync();

        PagedList<StreamListItemDto> page = (await sut.ListStreamsAsync(Channel, new())).Value;

        page.Items.Single(s => s.StreamId == "s-stale")
            .DurationSeconds.Should()
            .BeNull("a 30 day row was closed late; its end is not a real stream end");
        page.Items.Single(s => s.StreamId == "s-long").DurationSeconds.Should().Be(47 * 3600);
    }

    [Fact]
    public async Task ListStreams_counts_chat_chatters_and_follows_per_row_inside_each_window()
    {
        (ChannelAnalyticsService sut, AuthDbContext db) = Build();
        DateTimeOffset olderStart = StreamStart.AddDays(-2);
        DateTimeOffset olderEnd = olderStart.AddHours(2);
        db.Streams.AddRange(
            StreamRow("s-old", olderStart, olderEnd),
            StreamRow("s-new", StreamStart, StreamEnd),
            StreamRow("s-quiet", StreamStart.AddDays(-5), StreamStart.AddDays(-5).AddHours(1))
        );
        db.ChatMessages.AddRange(
            ChatLine("n-1", "viewer-a", StreamStart.AddMinutes(5)),
            ChatLine("n-2", "viewer-a", StreamStart.AddMinutes(6)),
            ChatLine("n-3", "viewer-b", StreamStart.AddMinutes(7)),
            ChatLine("n-4", "viewer-c", StreamStart.AddMinutes(8)),
            ChatLine("o-1", "viewer-a", olderStart.AddMinutes(10)),
            ChatLine("o-2", "viewer-d", olderStart.AddMinutes(20)),
            ChatLine("gap", "viewer-a", olderEnd.AddHours(1)),
            ChatLine("after", "viewer-a", StreamEnd.AddMinutes(1))
        );
        db.ChannelEvents.AddRange(
            EventRow("f-1", "channel.follow", StreamStart.AddMinutes(9)),
            EventRow("f-2", "channel.follow", StreamStart.AddMinutes(10)),
            EventRow("f-3", "channel.follow", olderStart.AddMinutes(30)),
            EventRow("sub", "channel.subscribe", StreamStart.AddMinutes(11)),
            EventRow("f-out", "channel.follow", StreamEnd.AddHours(2))
        );
        await db.SaveChangesAsync();

        PagedList<StreamListItemDto> page = (await sut.ListStreamsAsync(Channel, new())).Value;

        StreamListItemDto current = page.Items.Single(s => s.StreamId == "s-new");
        (current.TotalMessages, current.UniqueChatters, current.NewFollowers)
            .Should()
            .Be((4L, 3, 2));
        StreamListItemDto older = page.Items.Single(s => s.StreamId == "s-old");
        (older.TotalMessages, older.UniqueChatters, older.NewFollowers).Should().Be((2L, 2, 1));
        StreamListItemDto quiet = page.Items.Single(s => s.StreamId == "s-quiet");
        (quiet.TotalMessages, quiet.UniqueChatters, quiet.NewFollowers).Should().Be((0L, 0, 0));
    }

    [Fact]
    public async Task ListStreams_names_a_category_switched_to_mid_stream()
    {
        (ChannelAnalyticsService sut, AuthDbContext db) = Build();
        db.Streams.Add(StreamRow("s-1", StreamStart, StreamEnd));
        db.EventJournals.AddRange(
            CategoryUpdate(1, "Minecraft", StreamStart.AddHours(1)),
            CategoryUpdate(2, "Art", StreamEnd.AddHours(1))
        );
        await db.SaveChangesAsync();

        PagedList<StreamListItemDto> page = (await sut.ListStreamsAsync(Channel, new())).Value;

        page.Items.Single().Categories.Should().Equal("Minecraft", "Just Chatting");
    }

    [Fact]
    public async Task GetStream_does_not_count_gift_recipients_as_new_subscribers()
    {
        (ChannelAnalyticsService sut, AuthDbContext db) = Build();
        db.Streams.Add(StreamRow("s-1", StreamStart, StreamEnd));
        NomNomzBot.Domain.Identity.Entities.ChannelEvent paid = EventRow(
            "paid",
            "channel.subscribe",
            StreamStart.AddMinutes(1)
        );
        paid.Data = """{"isGift":false}""";
        db.ChannelEvents.Add(paid);
        for (int i = 0; i < 5; i++)
        {
            NomNomzBot.Domain.Identity.Entities.ChannelEvent gifted = EventRow(
                $"gifted-{i}",
                "channel.subscribe",
                StreamStart.AddMinutes(2)
            );
            gifted.Data = """{"isGift":true}""";
            db.ChannelEvents.Add(gifted);
        }

        await db.SaveChangesAsync();

        StreamAnalyticsDto stats = (await sut.GetStreamAsync(Channel, "s-1")).Value;

        stats.NewSubscribers.Should().Be(1);
    }

    private static NomNomzBot.Domain.EventStore.Entities.EventJournal CategoryUpdate(
        long position,
        string category,
        DateTimeOffset at
    ) =>
        new()
        {
            Id = position,
            EventId = Guid.CreateVersion7(),
            BroadcasterId = Channel,
            StreamPosition = position,
            EventType = "ChannelUpdatedEvent",
            EventVersion = 1,
            Source = "domain",
            Payload = $$"""{"NewGameName":"{{category}}"}""",
            Metadata = "{}",
            OccurredAt = at.UtcDateTime,
            RecordedAt = at.UtcDateTime,
        };

    [Fact]
    public async Task GetStream_folds_only_the_activity_inside_the_streams_window()
    {
        (ChannelAnalyticsService sut, AuthDbContext db) = Build();
        db.Streams.Add(StreamRow("s-1", StreamStart, StreamEnd, peak: 42));

        // Chat: two in-window lines from the same viewer + one from another; one line BEFORE the stream.
        db.ChatMessages.AddRange(
            ChatLine("m-1", "viewer-a", StreamStart.AddMinutes(5)),
            ChatLine("m-2", "viewer-a", StreamStart.AddMinutes(10)),
            ChatLine("m-3", "viewer-b", StreamStart.AddMinutes(15)),
            ChatLine("m-out", "viewer-a", StreamStart.AddMinutes(-30))
        );

        // Events: in-window follow/sub/cheer/redemption + an out-of-window follow.
        db.ChannelEvents.AddRange(
            EventRow("e-1", "channel.follow", StreamStart.AddMinutes(6)),
            EventRow("e-2", "channel.subscribe", StreamStart.AddMinutes(7)),
            EventRow("e-3", "channel.cheer", StreamStart.AddMinutes(8)),
            EventRow(
                "e-4",
                "channel.channel_points_custom_reward_redemption.add",
                StreamStart.AddMinutes(9)
            ),
            EventRow("e-out", "channel.follow", StreamEnd.AddMinutes(30))
        );

        // Commands: one successful in-window, one failed in-window, one successful after the end.
        db.CommandUsages.AddRange(
            UsageRow(1, successful: true, StreamStart.AddMinutes(20)),
            UsageRow(2, successful: false, StreamStart.AddMinutes(21)),
            UsageRow(3, successful: true, StreamEnd.AddMinutes(10))
        );
        await db.SaveChangesAsync();

        StreamAnalyticsDto stats = (await sut.GetStreamAsync(Channel, "s-1")).Value;

        stats.TotalMessages.Should().Be(3, "the pre-stream line is outside the window");
        stats.UniqueChatters.Should().Be(2);
        stats.NewFollowers.Should().Be(1, "the post-stream follow is outside the window");
        stats.NewSubscribers.Should().Be(1);
        stats.CheersCount.Should().Be(1);
        stats.RedemptionsCount.Should().Be(1);
        stats.CommandsRun.Should().Be(1, "only successful in-window commands count");
        stats.PeakViewers.Should().Be(42);
        stats.DurationSeconds.Should().Be(3 * 3600);
    }

    [Fact]
    public async Task GetStream_returns_the_transcript_chronologically_scoped_to_this_stream()
    {
        (ChannelAnalyticsService sut, AuthDbContext db) = Build();
        db.Streams.Add(StreamRow("s-1", StreamStart, StreamEnd, peak: 42));
        db.Streams.Add(
            StreamRow("s-other", StreamStart.AddDays(-1), StreamStart.AddDays(-1).AddHours(2))
        );
        db.VoiceTranscriptSegments.AddRange(
            new NomNomzBot.Domain.Commands.Entities.VoiceTranscriptSegment
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Channel,
                StreamId = "s-1",
                Text = "second line",
                SpokenAt = StreamStart.AddMinutes(10).UtcDateTime,
            },
            new NomNomzBot.Domain.Commands.Entities.VoiceTranscriptSegment
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Channel,
                StreamId = "s-1",
                Text = "first line",
                SpokenAt = StreamStart.AddMinutes(5).UtcDateTime,
            },
            // Belongs to a DIFFERENT stream — must never leak into s-1's transcript.
            new NomNomzBot.Domain.Commands.Entities.VoiceTranscriptSegment
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Channel,
                StreamId = "s-other",
                Text = "wrong stream",
                SpokenAt = StreamStart.AddMinutes(6).UtcDateTime,
            }
        );
        await db.SaveChangesAsync();

        StreamAnalyticsDto stats = (await sut.GetStreamAsync(Channel, "s-1")).Value;

        stats.Transcript.Select(t => t.Text).Should().Equal("first line", "second line");
    }

    [Fact]
    public async Task GetStream_on_a_live_stream_folds_up_to_now()
    {
        Microsoft.Extensions.Time.Testing.FakeTimeProvider clock = new(StreamStart.AddHours(1));
        (ChannelAnalyticsService sut, AuthDbContext db) = Build(clock);
        db.Streams.Add(StreamRow("s-live", StreamStart, ended: null));
        db.ChatMessages.Add(ChatLine("m-1", "viewer-a", StreamStart.AddMinutes(30)));
        await db.SaveChangesAsync();

        StreamAnalyticsDto stats = (await sut.GetStreamAsync(Channel, "s-live")).Value;

        stats.TotalMessages.Should().Be(1);
        stats.EndedAt.Should().BeNull();
        stats.DurationSeconds.Should().BeNull();
    }

    [Fact]
    public async Task GetStream_for_an_unknown_or_foreign_stream_is_not_found()
    {
        (ChannelAnalyticsService sut, AuthDbContext db) = Build();
        db.Streams.Add(
            new()
            {
                Id = "s-foreign",
                ChannelId = Guid.NewGuid(),
                StartedAt = StreamStart,
            }
        );
        await db.SaveChangesAsync();

        (await sut.GetStreamAsync(Channel, "nope")).ErrorCode.Should().Be("NOT_FOUND");
        (await sut.GetStreamAsync(Channel, "s-foreign"))
            .ErrorCode.Should()
            .Be("NOT_FOUND", "another channel's stream must never resolve");
    }

    private static NomNomzBot.Domain.Chat.Entities.ChatMessage ChatLine(
        string id,
        string userId,
        DateTimeOffset at
    ) =>
        new()
        {
            Id = id,
            BroadcasterId = Channel,
            UserId = userId,
            Username = userId,
            DisplayName = userId,
            UserType = "viewer",
            Message = "hi",
            CreatedAt = at.UtcDateTime,
        };

    private static NomNomzBot.Domain.Identity.Entities.ChannelEvent EventRow(
        string id,
        string type,
        DateTimeOffset at
    ) =>
        new()
        {
            Id = id,
            ChannelId = Channel,
            Type = type,
            CreatedAt = at.UtcDateTime,
        };

    private static NomNomzBot.Domain.Commands.Entities.CommandUsage UsageRow(
        long id,
        bool successful,
        DateTimeOffset at
    ) =>
        new()
        {
            Id = id,
            BroadcasterId = Channel,
            CommandNameSnapshot = "!hello",
            ViewerProfileId = Guid.CreateVersion7(),
            ViewerUserId = Guid.CreateVersion7(),
            WasSuccessful = successful,
            CreatedAt = at.UtcDateTime,
        };
}
