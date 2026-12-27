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
using System.Text.Json.Nodes;
using FluentAssertions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Contracts.YouTube;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Widgets;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>
/// Proves the labels widget shows its real value after an overlay reload. Each mode seeds from its true source:
/// the follower and sub counts from Twitch as an absolute <c>count</c> frame, the latest follower and sub from this
/// channel's newest stored event in the live alert shape, the top cheerer from the stored cheers. A failed Twitch
/// call gives no frame, never a 0.
/// </summary>
public sealed class LabelsSeedProviderTests : IDisposable
{
    private static readonly Guid Broadcaster = Guid.Parse("0192b000-0000-7000-8000-0000000000f1");
    private static readonly Guid OtherBroadcaster = Guid.Parse(
        "0192b000-0000-7000-8000-0000000000f2"
    );
    private static readonly DateTimeOffset WentLive = new(2026, 10, 7, 10, 0, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private static int _next;

    private readonly ITwitchChannelsApi _channels = Substitute.For<ITwitchChannelsApi>();
    private readonly ITwitchSubscriptionsApi _subscriptions =
        Substitute.For<ITwitchSubscriptionsApi>();
    private readonly IYouTubeMembersService _members = Substitute.For<IYouTubeMembersService>();
    private readonly IYouTubeChannelStatsService _youTubeStats =
        Substitute.For<IYouTubeChannelStatsService>();
    private readonly IChannelRegistry _registry = Substitute.For<IChannelRegistry>();
    private readonly WidgetSqliteTestDatabase _database = WidgetSqliteTestDatabase.Open();
    private readonly WidgetTestDbContext _ctx;

    public LabelsSeedProviderTests() => _ctx = _database.NewContext();

    public void Dispose()
    {
        _ctx.Dispose();
        _database.Dispose();
    }

    private LabelsSeedProvider Sut(DateTimeOffset? wentLiveAt = null)
    {
        _registry
            .Get(Broadcaster)
            .Returns(
                new ChannelContext
                {
                    BroadcasterId = Broadcaster,
                    TwitchChannelId = "1",
                    ChannelName = "c",
                    WentLiveAt = wentLiveAt,
                }
            );
        return new(_channels, _subscriptions, _members, _youTubeStats, _ctx, _registry);
    }

    private static Widget Labels(string label) =>
        new()
        {
            BroadcasterId = Broadcaster,
            Settings = new() { ["label"] = label },
        };

    private static JsonElement Body(WidgetSeedFrame frame) =>
        JsonSerializer.SerializeToElement(frame.Data, Wire);

    private static ChannelEvent Row(
        Guid channelId,
        string type,
        JsonObject data,
        DateTime createdAt
    ) =>
        new()
        {
            Id = $"label-{++_next}",
            ChannelId = channelId,
            Type = type,
            Data = data.ToJsonString(),
            CreatedAt = createdAt,
        };

    private static JsonObject FollowData(string name, string id, string login) =>
        new()
        {
            ["user"] = name,
            ["user.id"] = id,
            ["user.name"] = login,
            ["followed_at"] = "2026-10-07T09:00:00.0000000+00:00",
        };

    private async Task AddRows(params ChannelEvent[] rows)
    {
        _ctx.ChannelEvents.AddRange(rows);
        await _ctx.SaveChangesAsync();
    }

    [Fact]
    public async Task Follower_count_seeds_the_twitch_total_as_an_absolute_count_frame()
    {
        _channels
            .GetChannelFollowerCountAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(Result.Success(1234));

        IReadOnlyList<WidgetSeedFrame> frames = await Sut()
            .SeedAsync(Broadcaster, Labels("follower_count"), CancellationToken.None);

        frames.Should().ContainSingle();
        frames[0].EventType.Should().Be("count");
        frames[0].Data.Should().Be(new CountWidgetEventPayload("followers", 1234));
    }

    [Fact]
    public async Task Sub_count_seeds_the_twitch_total_as_an_absolute_count_frame()
    {
        _subscriptions
            .GetSubscriberCountAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(Result.Success(56));

        IReadOnlyList<WidgetSeedFrame> frames = await Sut()
            .SeedAsync(Broadcaster, Labels("sub_count"), CancellationToken.None);

        frames.Should().ContainSingle();
        frames[0].EventType.Should().Be("count");
        frames[0].Data.Should().Be(new CountWidgetEventPayload("subs", 56));
    }

    // Stoney, 2026-11-10: "all those features we have from twitch to match". A YouTube member is what a Twitch
    // subscriber is, so the label can show how many there are.
    [Fact]
    public async Task Member_count_seeds_the_youtube_total_as_an_absolute_count_frame()
    {
        _members
            .GetMemberCountAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(Result.Success(17));

        IReadOnlyList<WidgetSeedFrame> frames = await Sut()
            .SeedAsync(Broadcaster, Labels("member_count"), CancellationToken.None);

        frames.Should().ContainSingle();
        frames[0].EventType.Should().Be("count");
        frames[0].Data.Should().Be(new CountWidgetEventPayload("members", 17));
    }

    [Fact]
    public async Task Youtube_sub_count_seeds_the_subscriber_total_as_an_absolute_count_frame()
    {
        _youTubeStats
            .GetSubscriberCountAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(Result.Success(4210));

        IReadOnlyList<WidgetSeedFrame> frames = await Sut()
            .SeedAsync(Broadcaster, Labels("youtube_sub_count"), CancellationToken.None);

        frames.Should().ContainSingle();
        frames[0].EventType.Should().Be("count");
        frames[0].Data.Should().Be(new CountWidgetEventPayload("youtube_subs", 4210));
    }

    [Fact]
    public async Task A_hidden_youtube_sub_count_gives_no_frame_never_a_zero()
    {
        _youTubeStats
            .GetSubscriberCountAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(Result.Failure<int>("hidden", YouTubeChannelStatsErrors.Hidden));

        IReadOnlyList<WidgetSeedFrame> frames = await Sut()
            .SeedAsync(Broadcaster, Labels("youtube_sub_count"), CancellationToken.None);

        frames.Should().BeEmpty();
    }

    [Fact]
    public async Task Members_that_cannot_be_read_give_no_frame_never_a_zero()
    {
        _members
            .GetMemberCountAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(Result.Failure<int>("not allowed", "NOT_AVAILABLE"));

        IReadOnlyList<WidgetSeedFrame> frames = await Sut()
            .SeedAsync(Broadcaster, Labels("member_count"), CancellationToken.None);

        frames.Should().BeEmpty();
    }

    [Theory]
    [InlineData("follower_count")]
    [InlineData("sub_count")]
    public async Task A_failed_twitch_call_gives_no_frame_never_a_zero(string label)
    {
        _channels
            .GetChannelFollowerCountAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(Result.Failure<int>("missing scope", TwitchErrorCodes.MissingScope));
        _subscriptions
            .GetSubscriberCountAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(Result.Failure<int>("missing scope", TwitchErrorCodes.MissingScope));

        IReadOnlyList<WidgetSeedFrame> frames = await Sut()
            .SeedAsync(Broadcaster, Labels(label), CancellationToken.None);

        frames.Should().BeEmpty();
    }

    [Fact]
    public async Task Latest_follower_seeds_the_newest_own_follow_row_in_the_live_follow_shape()
    {
        await AddRows(
            Row(
                Broadcaster,
                "channel.follow",
                FollowData("OldOne", "11", "oldone"),
                new(2026, 10, 7, 8, 0, 0, DateTimeKind.Utc)
            ),
            Row(
                Broadcaster,
                "channel.follow",
                FollowData("NewestNel", "22", "newestnel"),
                new(2026, 10, 7, 9, 0, 0, DateTimeKind.Utc)
            ),
            Row(
                OtherBroadcaster,
                "channel.follow",
                FollowData("Stranger", "33", "stranger"),
                new(2026, 10, 7, 9, 30, 0, DateTimeKind.Utc)
            )
        );

        IReadOnlyList<WidgetSeedFrame> frames = await Sut()
            .SeedAsync(Broadcaster, Labels("latest_follower"), CancellationToken.None);

        frames.Should().ContainSingle();
        frames[0].EventType.Should().Be("follow");
        frames[0].OccurredAt.Should().Be(new(2026, 10, 7, 9, 0, 0, TimeSpan.Zero));
        JsonElement body = Body(frames[0]);
        body.GetProperty("displayName").GetString().Should().Be("NewestNel");
        body.GetProperty("userId").GetString().Should().Be("22");
        body.GetProperty("login").GetString().Should().Be("newestnel");
    }

    [Fact]
    public async Task Latest_follower_skips_the_names_of_a_lockdown_and_the_minute_before_it()
    {
        await AddRows(
            Row(
                Broadcaster,
                "channel.follow",
                FollowData("OldOne", "11", "oldone"),
                new(2026, 10, 7, 8, 0, 0, DateTimeKind.Utc)
            ),
            Row(
                Broadcaster,
                "channel.follow",
                FollowData("JustBefore", "22", "justbefore"),
                new(2026, 10, 7, 8, 59, 30, DateTimeKind.Utc)
            ),
            Row(
                Broadcaster,
                "channel.follow",
                FollowData("Raider", "33", "raider"),
                new(2026, 10, 7, 9, 5, 0, DateTimeKind.Utc)
            )
        );
        _ctx.LockdownWindows.Add(
            new LockdownWindowRecord
            {
                BroadcasterId = Broadcaster,
                Platform = "twitch",
                Trigger = "raid",
                StartedAt = new(2026, 10, 7, 9, 0, 0, DateTimeKind.Utc),
                ExpiresAt = new(2026, 10, 7, 9, 10, 0, DateTimeKind.Utc),
            }
        );
        await _ctx.SaveChangesAsync();

        IReadOnlyList<WidgetSeedFrame> frames = await Sut()
            .SeedAsync(Broadcaster, Labels("latest_follower"), CancellationToken.None);

        frames.Should().ContainSingle();
        Body(frames[0]).GetProperty("displayName").GetString().Should().Be("OldOne");
    }

    [Fact]
    public async Task Latest_follower_without_any_follow_row_gives_no_frame()
    {
        await AddRows(
            Row(
                OtherBroadcaster,
                "channel.follow",
                FollowData("Stranger", "33", "stranger"),
                new(2026, 10, 7, 9, 30, 0, DateTimeKind.Utc)
            )
        );

        IReadOnlyList<WidgetSeedFrame> frames = await Sut()
            .SeedAsync(Broadcaster, Labels("latest_follower"), CancellationToken.None);

        frames.Should().BeEmpty();
    }

    [Fact]
    public async Task Latest_sub_seeds_a_new_sub_row_as_a_subscription_frame()
    {
        await AddRows(
            Row(
                Broadcaster,
                "channel.subscription.message",
                new()
                {
                    ["user"] = "OldResubber",
                    ["user.id"] = "5",
                    ["tier"] = "1",
                    ["months"] = "3",
                    ["streak"] = "2",
                    ["message"] = "hi",
                },
                new(2026, 10, 7, 8, 0, 0, DateTimeKind.Utc)
            ),
            Row(
                Broadcaster,
                "channel.subscribe",
                new()
                {
                    ["user"] = "FreshSub",
                    ["user.id"] = "6",
                    ["tier"] = "2",
                },
                new(2026, 10, 7, 9, 0, 0, DateTimeKind.Utc)
            )
        );

        IReadOnlyList<WidgetSeedFrame> frames = await Sut()
            .SeedAsync(Broadcaster, Labels("latest_sub"), CancellationToken.None);

        frames.Should().ContainSingle();
        frames[0].EventType.Should().Be("subscription");
        frames[0].OccurredAt.Should().Be(new(2026, 10, 7, 9, 0, 0, TimeSpan.Zero));
        JsonElement body = Body(frames[0]);
        body.GetProperty("displayName").GetString().Should().Be("FreshSub");
        body.GetProperty("userId").GetString().Should().Be("6");
        body.GetProperty("tier").GetString().Should().Be("2");
    }

    [Fact]
    public async Task Latest_sub_seeds_a_newer_resub_row_as_a_resub_frame()
    {
        await AddRows(
            Row(
                Broadcaster,
                "channel.subscribe",
                new()
                {
                    ["user"] = "FreshSub",
                    ["user.id"] = "6",
                    ["tier"] = "1",
                },
                new(2026, 10, 7, 8, 0, 0, DateTimeKind.Utc)
            ),
            Row(
                Broadcaster,
                "channel.subscription.message",
                new()
                {
                    ["user"] = "LoyalLou",
                    ["user.id"] = "7",
                    ["tier"] = "3",
                    ["months"] = "14",
                    ["streak"] = "9",
                    ["message"] = "still here",
                },
                new(2026, 10, 7, 9, 0, 0, DateTimeKind.Utc)
            )
        );

        IReadOnlyList<WidgetSeedFrame> frames = await Sut()
            .SeedAsync(Broadcaster, Labels("latest_sub"), CancellationToken.None);

        frames.Should().ContainSingle();
        frames[0].EventType.Should().Be("resub");
        frames[0].OccurredAt.Should().Be(new(2026, 10, 7, 9, 0, 0, TimeSpan.Zero));
        JsonElement body = Body(frames[0]);
        body.GetProperty("displayName").GetString().Should().Be("LoyalLou");
        body.GetProperty("tier").GetString().Should().Be("3");
        body.GetProperty("months").GetInt32().Should().Be(14);
        body.GetProperty("streak").GetInt32().Should().Be(9);
        body.GetProperty("message").GetString().Should().Be("still here");
    }

    [Fact]
    public async Task Top_cheerer_seeds_the_streams_cheer_board_per_user()
    {
        await AddRows(
            Cheer("Ann", 100, WentLive.AddMinutes(5)),
            Cheer("Ann", 50, WentLive.AddMinutes(10)),
            Cheer("Bob", 120, WentLive.AddMinutes(20)),
            Cheer("Cyd", 9999, WentLive.AddHours(-2))
        );

        IReadOnlyList<WidgetSeedFrame> frames = await Sut(WentLive)
            .SeedAsync(Broadcaster, Labels("top_cheerer"), CancellationToken.None);

        frames.Should().OnlyContain(f => f.EventType == "cheer");
        frames
            .ToDictionary(
                f => Body(f).GetProperty("displayName").GetString()!,
                f => Body(f).GetProperty("bits").GetInt32()
            )
            .Should()
            .BeEquivalentTo(new Dictionary<string, int> { ["Ann"] = 150, ["Bob"] = 120 });
    }

    [Fact]
    public async Task Top_cheerer_while_offline_gives_no_frames()
    {
        await AddRows(Cheer("Ann", 100, WentLive.AddMinutes(5)));

        IReadOnlyList<WidgetSeedFrame> frames = await Sut()
            .SeedAsync(Broadcaster, Labels("top_cheerer"), CancellationToken.None);

        frames.Should().BeEmpty();
    }

    private static ChannelEvent Cheer(string user, int bits, DateTimeOffset at) =>
        Row(
            Broadcaster,
            "channel.cheer",
            new()
            {
                ["user"] = user,
                ["bits"] = bits.ToString(),
                ["anonymous"] = "false",
                ["occurredAt"] = at.ToString("O"),
            },
            new(2026, 10, 7, 11, 0, 0, DateTimeKind.Utc)
        );
}
