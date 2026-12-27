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
using NomNomzBot.Application.Contracts.YouTube;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Infrastructure.Chat.YouTube;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat.YouTube;

/// <summary>
/// S030-a — proves <see cref="YouTubeLiveChatEventTranslator"/> maps each of the six real
/// Google-documented <c>snippet.type</c> supporter events to the SAME canonical domain event Twitch
/// EventSub / Kick's webhook ingest publish for the equivalent concept (supporter-events.md §4.1), with
/// the actual field values carried over — not merely "an event was raised".
///
/// S-YT-STICKER-IMAGE — also proves a <c>superStickerEvent</c>'s sticker id is resolved to OUR OWN channel
/// asset URL through <see cref="IYouTubeSuperStickerAssetResolver"/> — never the raw CDN URL — and that
/// every other event type (including a Super Chat, which has no sticker) carries a null <c>ImageUrl</c>.
/// </summary>
public sealed class YouTubeLiveChatEventTranslatorTests
{
    private static readonly Guid TenantId = Guid.Parse("0199b000-0000-7000-8000-0000000000d1");
    private static readonly DateTimeOffset PublishedAt = new(2026, 7, 10, 12, 0, 0, TimeSpan.Zero);

    /// <summary>A resolver that never resolves — the default for tests where sticker images are irrelevant.</summary>
    private static IYouTubeSuperStickerAssetResolver NoImages()
    {
        IYouTubeSuperStickerAssetResolver resolver =
            Substitute.For<IYouTubeSuperStickerAssetResolver>();
        resolver
            .ResolveAssetUrlAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((string?)null);
        return resolver;
    }

    [Fact]
    public async Task A_plain_text_message_translates_to_nothing()
    {
        YouTubeLiveChatMessage message = Message("textMessageEvent");

        (await YouTubeLiveChatEventTranslator.TranslateAsync(message, TenantId, NoImages()))
            .Should()
            .BeNull();
    }

    [Fact]
    public async Task A_gift_membership_received_message_maps_to_a_gift_received_event_paired_with_its_gifter()
    {
        YouTubeLiveChatMessage message = Message(
            "giftMembershipReceivedEvent",
            giftMembershipReceivedDetails: new("Gold Member", "UCgifter", "mg-1")
        );

        IProviderScopedEvent? result = await YouTubeLiveChatEventTranslator.TranslateAsync(
            message,
            TenantId,
            NoImages(),
            gifterDisplayName: "Gifter"
        );

        GiftSubscriptionReceivedEvent received = result
            .Should()
            .BeOfType<GiftSubscriptionReceivedEvent>()
            .Subject;
        received.Provider.Should().Be(AuthEnums.Platform.YouTube);
        received.BroadcasterId.Should().Be(TenantId);
        received.OccurredAt.Should().Be(PublishedAt);
        received.RecipientUserId.Should().Be("UCauthor", "the line's author is the recipient");
        received.RecipientDisplayName.Should().Be("Author");
        received.GifterUserId.Should().Be("UCgifter");
        received.GifterDisplayName.Should().Be("Gifter");
        received.IsAnonymous.Should().BeFalse();
        received.Tier.Should().Be("Gold Member");
        received
            .CommunityGiftId.Should()
            .Be(
                "mg-1",
                "the gifter's membershipGiftingEvent is the batch this recipient belongs to"
            );
    }

    [Fact]
    public async Task A_gift_received_without_a_known_gifter_name_falls_back_to_the_gifter_channel_id()
    {
        YouTubeLiveChatMessage message = Message(
            "giftMembershipReceivedEvent",
            giftMembershipReceivedDetails: new("Gold Member", "UCgifter", "mg-1")
        );

        IProviderScopedEvent? result = await YouTubeLiveChatEventTranslator.TranslateAsync(
            message,
            TenantId,
            NoImages()
        );

        result
            .Should()
            .BeOfType<GiftSubscriptionReceivedEvent>()
            .Which.GifterDisplayName.Should()
            .Be("UCgifter");
    }

    [Fact]
    public void A_gift_membership_received_message_is_also_the_recipients_gifted_new_subscription()
    {
        YouTubeLiveChatMessage message = Message(
            "giftMembershipReceivedEvent",
            giftMembershipReceivedDetails: new("Gold Member", "UCgifter", "mg-1")
        );

        NewSubscriptionEvent? subscription =
            YouTubeLiveChatEventTranslator.TranslateGiftedSubscription(message, TenantId);

        subscription.Should().NotBeNull();
        subscription!.Provider.Should().Be(AuthEnums.Platform.YouTube);
        subscription.BroadcasterId.Should().Be(TenantId);
        subscription.UserId.Should().Be("UCauthor");
        subscription.UserDisplayName.Should().Be("Author");
        subscription.Tier.Should().Be("Gold Member");
        subscription
            .IsGift.Should()
            .BeTrue("Twitch's channel.subscribe marks a gifted sub the same way");
    }

    [Fact]
    public void Only_a_gift_membership_received_message_is_a_gifted_new_subscription()
    {
        YouTubeLiveChatMessage message = Message(
            "newSponsorEvent",
            newSponsorDetails: new("Gold Member", false)
        );

        YouTubeLiveChatEventTranslator
            .TranslateGiftedSubscription(message, TenantId)
            .Should()
            .BeNull();
    }

    [Fact]
    public async Task A_super_chat_maps_to_a_provider_scoped_cheer_event_with_the_amount_in_minor_units()
    {
        YouTubeLiveChatMessage message = Message(
            "superChatEvent",
            superChatDetails: new(
                AmountMicros: 5_000_000, // $5.00
                Currency: "USD",
                AmountDisplayString: "$5.00",
                UserComment: "great stream!",
                Tier: 2
            )
        );

        IProviderScopedEvent? result = await YouTubeLiveChatEventTranslator.TranslateAsync(
            message,
            TenantId,
            NoImages()
        );

        CheerEvent cheer = result.Should().BeOfType<CheerEvent>().Subject;
        cheer.Provider.Should().Be(AuthEnums.Platform.YouTube);
        cheer.BroadcasterId.Should().Be(TenantId);
        cheer.OccurredAt.Should().Be(PublishedAt);
        cheer.UserId.Should().Be("UCauthor");
        cheer.UserDisplayName.Should().Be("Author");
        cheer.Bits.Should().Be(500, "5,000,000 micros / 10,000 == 500 minor units ($5.00)");
        cheer.Currency.Should().Be("USD");
        cheer.AmountDisplay.Should().Be("$5.00", "the alert shows money, not 500 bits");
        cheer.Message.Should().Be("great stream!");
        cheer.IsAnonymous.Should().BeFalse();
        cheer.ImageUrl.Should().BeNull("a Super Chat carries no sticker — only Super Stickers do");
    }

    [Fact]
    public async Task A_super_sticker_maps_to_a_provider_scoped_cheer_event_carrying_the_sticker_alt_text()
    {
        YouTubeLiveChatMessage message = Message(
            "superStickerEvent",
            superStickerDetails: new(
                StickerId: "sticker-42",
                AltText: ":heart:",
                AmountMicros: 2_000_000, // $2.00
                Currency: "USD",
                AmountDisplayString: "$2.00",
                Tier: 1
            )
        );

        IProviderScopedEvent? result = await YouTubeLiveChatEventTranslator.TranslateAsync(
            message,
            TenantId,
            NoImages()
        );

        CheerEvent cheer = result.Should().BeOfType<CheerEvent>().Subject;
        cheer.Provider.Should().Be(AuthEnums.Platform.YouTube);
        cheer.Bits.Should().Be(200, "2,000,000 micros / 10,000 == 200 minor units ($2.00)");
        cheer.Message.Should().Be(":heart:");
        cheer.IsAnonymous.Should().BeFalse();
    }

    [Fact]
    public async Task A_super_sticker_carries_the_resolved_OWN_asset_url_from_its_sticker_id()
    {
        YouTubeLiveChatMessage message = Message(
            "superStickerEvent",
            superStickerDetails: new(
                StickerId: "sticker-42",
                AltText: ":heart:",
                AmountMicros: 2_000_000,
                Currency: "USD",
                AmountDisplayString: "$2.00",
                Tier: 1
            )
        );
        IYouTubeSuperStickerAssetResolver resolver =
            Substitute.For<IYouTubeSuperStickerAssetResolver>();
        resolver
            .ResolveAssetUrlAsync(TenantId, "sticker-42", Arg.Any<CancellationToken>())
            .Returns(
                "/api/v1/assets/file/0199b000-0000-7000-8000-0000000000d1/yt-sticker-sticker-42?v=1"
            );

        IProviderScopedEvent? result = await YouTubeLiveChatEventTranslator.TranslateAsync(
            message,
            TenantId,
            resolver
        );

        CheerEvent cheer = result.Should().BeOfType<CheerEvent>().Subject;
        cheer
            .ImageUrl.Should()
            .Be(
                "/api/v1/assets/file/0199b000-0000-7000-8000-0000000000d1/yt-sticker-sticker-42?v=1"
            )
            .And.NotContain(
                "googleusercontent.com",
                "the alert must carry OUR OWN asset URL, never Google's raw CDN URL"
            );
    }

    [Fact]
    public async Task An_unresolvable_sticker_id_degrades_to_a_null_image_url_without_throwing()
    {
        YouTubeLiveChatMessage message = Message(
            "superStickerEvent",
            superStickerDetails: new(
                StickerId: "unknown-sticker",
                AltText: ":heart:",
                AmountMicros: 2_000_000,
                Currency: "USD",
                AmountDisplayString: "$2.00",
                Tier: 1
            )
        );

        IProviderScopedEvent? result = await YouTubeLiveChatEventTranslator.TranslateAsync(
            message,
            TenantId,
            NoImages()
        );

        CheerEvent cheer = result.Should().BeOfType<CheerEvent>().Subject;
        cheer.ImageUrl.Should().BeNull();
    }

    [Fact]
    public async Task A_new_sponsor_maps_to_a_provider_scoped_new_subscription_event()
    {
        YouTubeLiveChatMessage message = Message(
            "newSponsorEvent",
            newSponsorDetails: new("Bronze Member", IsUpgrade: false)
        );

        IProviderScopedEvent? result = await YouTubeLiveChatEventTranslator.TranslateAsync(
            message,
            TenantId,
            NoImages()
        );

        NewSubscriptionEvent sub = result.Should().BeOfType<NewSubscriptionEvent>().Subject;
        sub.Provider.Should().Be(AuthEnums.Platform.YouTube);
        sub.BroadcasterId.Should().Be(TenantId);
        sub.OccurredAt.Should().Be(PublishedAt);
        sub.UserId.Should().Be("UCauthor");
        sub.UserDisplayName.Should().Be("Author");
        sub.Tier.Should().Be("Bronze Member");
    }

    [Fact]
    public async Task A_member_milestone_maps_to_a_provider_scoped_resubscription_event_with_the_member_month()
    {
        YouTubeLiveChatMessage message = Message(
            "memberMilestoneChatEvent",
            memberMilestoneChatDetails: new("6 months strong!", MemberMonth: 6, "Silver Member")
        );

        IProviderScopedEvent? result = await YouTubeLiveChatEventTranslator.TranslateAsync(
            message,
            TenantId,
            NoImages()
        );

        ResubscriptionEvent resub = result.Should().BeOfType<ResubscriptionEvent>().Subject;
        resub.Provider.Should().Be(AuthEnums.Platform.YouTube);
        resub.BroadcasterId.Should().Be(TenantId);
        resub.UserId.Should().Be("UCauthor");
        resub.UserDisplayName.Should().Be("Author");
        resub.Tier.Should().Be("Silver Member");
        resub.CumulativeMonths.Should().Be(6);
        resub.StreakMonths.Should().BeNull("YouTube does not report streaks — never invent one");
        resub.Message.Should().Be("6 months strong!");
    }

    [Fact]
    public async Task A_member_milestone_with_no_comment_carries_a_null_message()
    {
        YouTubeLiveChatMessage message = Message(
            "memberMilestoneChatEvent",
            memberMilestoneChatDetails: new(string.Empty, MemberMonth: 12, "Gold Member")
        );

        ResubscriptionEvent resub = (
            await YouTubeLiveChatEventTranslator.TranslateAsync(message, TenantId, NoImages())
        )
            .Should()
            .BeOfType<ResubscriptionEvent>()
            .Subject;

        resub.Message.Should().BeNull();
    }

    [Fact]
    public async Task A_membership_gifting_batch_maps_to_a_provider_scoped_gift_subscription_event()
    {
        YouTubeLiveChatMessage message = Message(
            "membershipGiftingEvent",
            membershipGiftingDetails: new(GiftMembershipsCount: 5, "Gold Member")
        );

        IProviderScopedEvent? result = await YouTubeLiveChatEventTranslator.TranslateAsync(
            message,
            TenantId,
            NoImages()
        );

        GiftSubscriptionEvent gift = result.Should().BeOfType<GiftSubscriptionEvent>().Subject;
        gift.Provider.Should().Be(AuthEnums.Platform.YouTube);
        gift.BroadcasterId.Should().Be(TenantId);
        gift.GifterUserId.Should().Be("UCauthor");
        gift.GifterDisplayName.Should().Be("Author");
        gift.Tier.Should().Be("Gold Member");
        gift.GiftCount.Should().Be(5);
        gift.IsAnonymous.Should().BeFalse();
        gift.Recipients.Should()
            .BeEmpty("YouTube does not enumerate recipients on the gifter's message, unlike Kick");
    }

    [Fact]
    public async Task A_deleted_message_notice_maps_to_the_chat_message_deleted_event()
    {
        YouTubeLiveChatMessage message = Message("messageDeletedEvent") with
        {
            MessageDeletedDetails = new("msg-gone"),
        };

        IProviderScopedEvent? result = await YouTubeLiveChatEventTranslator.TranslateAsync(
            message,
            TenantId,
            NoImages()
        );

        ChatMessageDeletedEvent deleted = result
            .Should()
            .BeOfType<ChatMessageDeletedEvent>()
            .Subject;
        deleted.Provider.Should().Be(AuthEnums.Platform.YouTube);
        deleted.BroadcasterId.Should().Be(TenantId);
        deleted.MessageId.Should().Be("msg-gone");
        deleted.DeletedByUserId.Should().Be("UCauthor", "the notice's author is the moderator");
        deleted.TargetUserId.Should().BeEmpty("YouTube does not name whose line was removed");
    }

    [Fact]
    public async Task A_permanent_ban_notice_maps_to_the_user_banned_event()
    {
        YouTubeLiveChatMessage message = Message("userBannedEvent") with
        {
            UserBannedDetails = new("UCtroll", "Troll", "permanent", null),
        };

        IProviderScopedEvent? result = await YouTubeLiveChatEventTranslator.TranslateAsync(
            message,
            TenantId,
            NoImages()
        );

        UserBannedEvent ban = result.Should().BeOfType<UserBannedEvent>().Subject;
        ban.Provider.Should().Be(AuthEnums.Platform.YouTube);
        ban.BroadcasterId.Should().Be(TenantId);
        ban.TargetUserId.Should().Be("UCtroll");
        ban.TargetDisplayName.Should().Be("Troll");
        ban.ModeratorUserId.Should().Be("UCauthor");
        ban.ModeratorDisplayName.Should().Be("Author");
    }

    [Fact]
    public async Task A_temporary_ban_notice_maps_to_a_timeout_with_its_duration()
    {
        YouTubeLiveChatMessage message = Message("userBannedEvent") with
        {
            UserBannedDetails = new("UCtroll", "Troll", "temporary", 300),
        };

        IProviderScopedEvent? result = await YouTubeLiveChatEventTranslator.TranslateAsync(
            message,
            TenantId,
            NoImages()
        );

        UserTimedOutEvent timeout = result.Should().BeOfType<UserTimedOutEvent>().Subject;
        timeout.Provider.Should().Be(AuthEnums.Platform.YouTube);
        timeout.TargetUserId.Should().Be("UCtroll");
        timeout.ModeratorUserId.Should().Be("UCauthor");
        timeout.DurationSeconds.Should().Be(300);
    }

    [Theory]
    [InlineData("textMessageEvent", true)]
    [InlineData("superChatEvent", true)]
    [InlineData("superStickerEvent", true)]
    [InlineData("newSponsorEvent", true)]
    [InlineData("memberMilestoneChatEvent", true)]
    [InlineData("membershipGiftingEvent", true)]
    [InlineData("giftMembershipReceivedEvent", true)]
    [InlineData("messageDeletedEvent", false)]
    [InlineData("userBannedEvent", false)]
    [InlineData("pollEvent", false)]
    [InlineData("chatEndedEvent", false)]
    [InlineData("sponsorOnlyModeStartedEvent", false)]
    [InlineData("someFutureEvent", false)]
    public void Only_lines_a_person_wrote_or_a_supporter_notice_are_chat_lines(
        string snippetType,
        bool isChatLine
    ) => YouTubeLiveChatEventTranslator.IsChatLine(snippetType).Should().Be(isChatLine);

    private static YouTubeLiveChatMessage Message(
        string snippetType,
        YouTubeSuperChatDetails? superChatDetails = null,
        YouTubeSuperStickerDetails? superStickerDetails = null,
        YouTubeNewSponsorDetails? newSponsorDetails = null,
        YouTubeMemberMilestoneChatDetails? memberMilestoneChatDetails = null,
        YouTubeMembershipGiftingDetails? membershipGiftingDetails = null,
        YouTubeGiftMembershipReceivedDetails? giftMembershipReceivedDetails = null
    ) =>
        new(
            Id: "msg-1",
            AuthorChannelId: "UCauthor",
            AuthorDisplayName: "Author",
            DisplayText: "text",
            PublishedAt: PublishedAt,
            IsModerator: false,
            IsOwner: false,
            IsMember: true,
            SnippetType: snippetType,
            SuperChatDetails: superChatDetails,
            SuperStickerDetails: superStickerDetails,
            NewSponsorDetails: newSponsorDetails,
            MemberMilestoneChatDetails: memberMilestoneChatDetails,
            MembershipGiftingDetails: membershipGiftingDetails,
            GiftMembershipReceivedDetails: giftMembershipReceivedDetails
        );
}
