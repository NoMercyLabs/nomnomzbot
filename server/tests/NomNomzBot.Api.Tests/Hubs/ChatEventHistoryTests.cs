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
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Rewards.Events;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// The chat page after a reload: every event line is back in its own place in time, once, for the right channel,
/// and a viewer gets only the public kinds. Each test stores the event through its real writer.
/// </summary>
public sealed class ChatEventHistoryTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000c13b");
    private static readonly Guid OtherChannel = Guid.Parse("0192a000-0000-7000-8000-00000000c13c");
    private static readonly DateTimeOffset Noon = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    public static TheoryData<string> EveryType => [.. ChatEventCases.ByType.Keys];

    private static Task<List<DashboardChatMessageDto>> ReadAsync(
        WidgetTestDbContext db,
        ChatAudience audience = ChatAudience.Team,
        List<DashboardChatMessageDto>? messages = null,
        int limit = 50,
        Guid? channel = null,
        IHeldTextService? heldText = null
    ) =>
        TestChatEventHistory
            .On(db, heldText)
            .MergeAsync(
                channel ?? Channel,
                messages ?? [],
                limit,
                audience,
                CancellationToken.None
            );

    private static DashboardChatMessageDto Line(string id, DateTimeOffset at) =>
        new(
            id,
            Channel.ToString(),
            "u9",
            "Bo",
            "bo",
            id,
            [],
            "viewer",
            false,
            false,
            false,
            false,
            false,
            false,
            [],
            0,
            null,
            "text",
            null,
            null,
            null,
            at.UtcDateTime.ToString("O")
        );

    [Theory]
    [MemberData(nameof(EveryType))]
    public async Task An_event_comes_back_after_a_reload(string type)
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        ChatEventCase expected = ChatEventCases.ByType[type];
        await expected.Fire(db, Channel, Noon);

        List<DashboardChatMessageDto> lines = await ReadAsync(db);

        DashboardChatMessageDto line = lines.Should().ContainSingle().Subject;
        line.Kind.Should().Be("event");
        line.Event.Should().Be(expected.Event);
        line.UserId.Should().Be(expected.UserId);
        line.DisplayName.Should().Be(expected.DisplayName);
        line.ChannelId.Should().Be(Channel.ToString());
        DateTimeOffset.Parse(line.Timestamp).Should().Be(Noon);
    }

    [Theory]
    [InlineData("twitch", 100, null, null)]
    [InlineData("kick", 100, null, null)]
    [InlineData("youtube", 550, "$5.50", null)]
    [InlineData("youtube", 200, "$2.00", "https://example.com/sticker.png")]
    [InlineData("youtube", 550, null, null)]
    public async Task A_cheer_comes_back_with_its_platform_price_and_picture(
        string provider,
        int count,
        string? price,
        string? picture
    )
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        await ChatEventWriters.Journal(
            db,
            new CheerEvent
            {
                BroadcasterId = Channel,
                OccurredAt = Noon,
                Provider = provider,
                UserId = "u1",
                UserDisplayName = "Ana",
                Bits = count,
                Message = "nice",
                IsAnonymous = false,
                AmountDisplay = price,
                ImageUrl = picture,
            }
        );

        List<DashboardChatMessageDto> lines = await ReadAsync(db);

        DashboardChatMessageDto line = lines.Should().ContainSingle().Subject;
        line.Provider.Should().Be(provider);
        line.Event.Should()
            .Be(new ChatEventDto("cheer", Amount: count, AmountDisplay: price, ImageUrl: picture));
    }

    [Fact]
    public async Task A_reward_comes_back_as_its_redemption_line()
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        await RewardAsync(db);

        List<DashboardChatMessageDto> lines = await ReadAsync(db);

        DashboardChatMessageDto line = lines.Should().ContainSingle().Subject;
        line.Id.Should().Be("redemption:r-1");
        line.MessageType.Should().Be("redemption");
        line.Redemption.Should()
            .Be(new ChatRedemptionDto("reward", "Hydrate", 300, "channel_points"));
        line.DisplayName.Should().Be("Ana");
        // The viewer's own text is scrubbed from the log on purpose.
        line.Message.Should().BeEmpty();
    }

    [Fact]
    public async Task An_automatic_reward_comes_back_as_its_redemption_line()
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        await new AutomaticRewardBroadcastHandler(
            Substitute.For<IDashboardNotifier>(),
            db
        ).HandleAsync(
            new()
            {
                BroadcasterId = Channel,
                OccurredAt = Noon,
                RedemptionId = "auto-1",
                UserId = "u1",
                UserLogin = "ana",
                UserDisplayName = "Ana",
                RewardType = "random_sub_emote_unlock",
                Cost = 50,
            }
        );

        await ExpectRedemptionAsync(
            db,
            "redemption:auto-1",
            new("automatic_reward", "random_sub_emote_unlock", 50, "channel_points")
        );
    }

    [Fact]
    public async Task A_power_up_comes_back_as_its_redemption_line()
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        BitsUsedEvent used = new()
        {
            BroadcasterId = Channel,
            OccurredAt = Noon,
            UserId = "u1",
            UserLogin = "ana",
            UserDisplayName = "Ana",
            Type = "power_up",
            PowerUpType = "celebration",
            Bits = 100,
        };
        await new PowerUpBroadcastHandler(Substitute.For<IDashboardNotifier>(), db).HandleAsync(
            used
        );

        await ExpectRedemptionAsync(
            db,
            $"redemption:{used.EventId}",
            new("power_up", "celebration", 100, "bits")
        );
    }

    [Fact]
    public async Task A_custom_power_up_comes_back_as_its_redemption_line()
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        await new CustomPowerUpBroadcastHandler(
            Substitute.For<IDashboardNotifier>(),
            db
        ).HandleAsync(
            new()
            {
                BroadcasterId = Channel,
                OccurredAt = Noon,
                RedemptionId = "custom-1",
                UserId = "u1",
                UserLogin = "ana",
                UserDisplayName = "Ana",
                PowerUpId = "power-1",
                PowerUpTitle = "Confetti",
                Bits = 200,
                Status = "unfulfilled",
            }
        );

        await ExpectRedemptionAsync(
            db,
            "redemption:custom-1",
            new("custom_power_up", "Confetti", 200, "bits")
        );
    }

    private static async Task ExpectRedemptionAsync(
        WidgetTestDbContext db,
        string id,
        ChatRedemptionDto redemption
    )
    {
        List<DashboardChatMessageDto> lines = await ReadAsync(db);

        DashboardChatMessageDto line = lines.Should().ContainSingle().Subject;
        line.Id.Should().Be(id);
        line.MessageType.Should().Be("redemption");
        line.Redemption.Should().Be(redemption);
        line.UserId.Should().Be("u1");
        line.DisplayName.Should().Be("Ana");
        line.Username.Should().Be("ana");
        DateTimeOffset.Parse(line.Timestamp).Should().Be(Noon);
    }

    [Fact]
    public async Task A_hype_train_level_is_one_line_however_often_the_train_ticks()
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        await FireAsync(db, "hype_train_begin", Noon);
        await FireAsync(db, "hype_train_progress", Noon.AddSeconds(10));
        await FireAsync(db, "hype_train_progress", Noon.AddSeconds(20));

        List<DashboardChatMessageDto> lines = await ReadAsync(db);

        lines
            .Select(line => line.Event)
            .Should()
            .Equal(
                new ChatEventDto("hype_train_begin", Amount: 1),
                new ChatEventDto("hype_train_progress", Amount: 3)
            );
    }

    private static Task RewardAsync(WidgetTestDbContext db) =>
        ChatEventWriters.Journal(
            db,
            new RewardRedeemedEvent
            {
                BroadcasterId = Channel,
                OccurredAt = Noon,
                RewardId = "reward-1",
                RewardTitle = "Hydrate",
                RedemptionId = "r-1",
                UserId = "u1",
                UserDisplayName = "Ana",
                Cost = 300,
                UserInput = "drink up",
            }
        );

    [Fact]
    public async Task Events_stand_between_the_messages_by_the_moment_they_happened()
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        await FireAsync(db, "raid", Noon.AddSeconds(30));
        await FireAsync(db, "follow", Noon.AddSeconds(10));

        List<DashboardChatMessageDto> lines = await ReadAsync(
            db,
            messages: [Line("m1", Noon), Line("m2", Noon.AddSeconds(20))]
        );

        lines
            .Select(line => line.Event?.Type ?? line.Id)
            .Should()
            .Equal("m1", "follow", "m2", "raid");
    }

    [Fact]
    public async Task The_limit_counts_messages_and_events_together()
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        await FireAsync(db, "follow", Noon.AddSeconds(-60));
        await FireAsync(db, "raid", Noon.AddSeconds(30));

        List<DashboardChatMessageDto> lines = await ReadAsync(
            db,
            messages: [Line("m1", Noon), Line("m2", Noon.AddSeconds(20))],
            limit: 2
        );

        lines.Select(line => line.Event?.Type ?? line.Id).Should().Equal("m2", "raid");
    }

    [Theory]
    [InlineData("subscription", "sub", 0)]
    [InlineData("resub", "resub", 0)]
    [InlineData("gift", "community_sub_gift", 0)]
    [InlineData("raid", "raid", 0)]
    [InlineData("cheer", null, 500)]
    public async Task An_event_the_chat_already_tells_shows_once(
        string type,
        string? noticeType,
        int bits
    )
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        await FireAsync(db, type, Noon.AddSeconds(2));
        await FireAsync(db, "follow", Noon.AddSeconds(3));
        DashboardChatMessageDto told = Line("told", Noon) with
        {
            UserId = "u1",
            Kind = noticeType is null ? "message" : "notice",
            NoticeType = noticeType,
            BitsAmount = bits,
        };

        List<DashboardChatMessageDto> lines = await ReadAsync(db, messages: [told]);

        lines.Select(line => line.Event?.Type ?? line.Id).Should().Equal("told", "follow");
    }

    [Fact]
    public async Task An_anonymous_gift_the_chat_already_tells_shows_once()
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        await AnonymousGiftAsync(db);
        await FireAsync(db, "follow", Noon.AddSeconds(3));
        DashboardChatMessageDto told = Line("told", Noon) with
        {
            UserId = "274598607",
            Username = "ananonymousgifter",
            Kind = "notice",
            NoticeType = "community_sub_gift",
        };

        List<DashboardChatMessageDto> lines = await ReadAsync(db, messages: [told]);

        lines.Select(line => line.Event?.Type ?? line.Id).Should().Equal("told", "follow");
    }

    [Theory]
    [InlineData(ChatAudience.Team)]
    [InlineData(ChatAudience.Viewers)]
    public async Task An_anonymous_gifter_stays_anonymous(ChatAudience audience)
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        await AnonymousGiftAsync(db);

        List<DashboardChatMessageDto> lines = await ReadAsync(db, audience);

        DashboardChatMessageDto line = lines.Should().ContainSingle().Subject;
        line.DisplayName.Should().Be("Anonymous");
        line.Username.Should().Be("Anonymous");
        line.UserId.Should().BeEmpty();
    }

    private static Task AnonymousGiftAsync(WidgetTestDbContext db) =>
        ChatEventWriters.Journal(
            db,
            new GiftSubscriptionEvent
            {
                BroadcasterId = Channel,
                OccurredAt = Noon,
                GifterUserId = "274598607",
                GifterDisplayName = "SecretAna",
                Tier = "1000",
                GiftCount = 5,
                IsAnonymous = true,
                Recipients = [],
            }
        );

    [Fact]
    public async Task A_viewer_gets_only_the_public_kinds()
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        foreach (ChatEventCase kind in ChatEventCases.ByType.Values)
            await kind.Fire(db, Channel, Noon);
        await RewardAsync(db);

        List<DashboardChatMessageDto> lines = await ReadAsync(db, ChatAudience.Viewers);

        string[] teamOnly =
        [
            "follow",
            "moderator_added",
            "moderator_removed",
            "vip_added",
            "vip_removed",
        ];
        lines
            .Select(line => line.Event?.Type ?? line.MessageType)
            .Should()
            .BeEquivalentTo(ChatEventCases.ByType.Keys.Except(teamOnly).Append("redemption"));
    }

    [Fact]
    public async Task A_channel_never_gets_the_events_of_another_channel()
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        await FireAsync(db, "raid", Noon);
        await ChatEventCases.ByType["follow"].Fire(db, OtherChannel, Noon);

        List<DashboardChatMessageDto> mine = await ReadAsync(db);
        List<DashboardChatMessageDto> theirs = await ReadAsync(db, channel: OtherChannel);

        mine.Select(line => line.Event?.Type).Should().Equal("raid");
        theirs.Select(line => line.Event?.Type).Should().Equal("follow");
    }

    [Fact]
    public async Task A_name_held_by_moderation_comes_back_as_the_placeholder()
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        await FireAsync(db, "raid", Noon);
        IHeldTextService heldText = Substitute.For<IHeldTextService>();
        heldText
            .IsChatLineHeldAsync(
                Channel,
                "u1",
                "Ana",
                Arg.Any<DateTimeOffset>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(true);

        List<DashboardChatMessageDto> lines = await ReadAsync(db, heldText: heldText);

        DashboardChatMessageDto line = lines.Should().ContainSingle().Subject;
        line.DisplayName.Should().Be("A raiding channel");
        line.Username.Should().Be("A raiding channel");
    }

    // The alert handler writes the row first; the journal fold replaces it moments later. Both read the same.
    [Theory]
    [InlineData(
        "channel.subscription.message",
        """{"tier":"2","months":"14","user":"Ana","user.id":"u1","provider":"twitch"}""",
        "resub"
    )]
    [InlineData(
        "channel.subscription.gift",
        """{"tier":"1","count":"5","anonymous":"false","user":"Ana","user.id":"u1"}""",
        "gift"
    )]
    [InlineData(
        "channel.cheer",
        """{"bits":"500","anonymous":"false","user":"Ana","user.id":"u1"}""",
        "cheer"
    )]
    [InlineData("channel.raid", """{"viewers":"42","user":"Ana","user.id":"u1"}""", "raid")]
    public async Task A_row_of_the_alert_handler_reads_like_the_journal_row(
        string storedType,
        string data,
        string type
    )
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        db.ChannelEvents.Add(
            new()
            {
                Id = "row-1",
                ChannelId = Channel,
                Type = storedType,
                Data = data,
                CreatedAt = Noon.UtcDateTime,
            }
        );
        await db.SaveChangesAsync();

        List<DashboardChatMessageDto> lines = await ReadAsync(db);

        DashboardChatMessageDto line = lines.Should().ContainSingle().Subject;
        line.Event.Should().Be(ChatEventCases.ByType[type].Event);
        line.DisplayName.Should().Be("Ana");
        line.UserId.Should().Be("u1");
    }

    private static Task FireAsync(WidgetTestDbContext db, string type, DateTimeOffset at) =>
        ChatEventCases.ByType[type].Fire(db, Channel, at);
}
