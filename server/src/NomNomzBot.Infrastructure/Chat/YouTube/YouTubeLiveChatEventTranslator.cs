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

using NomNomzBot.Application.Contracts.YouTube;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Rewards.Events;

namespace NomNomzBot.Infrastructure.Chat.YouTube;

/// <summary>
/// S030-a — translates the six YouTube <c>snippet.type</c> supporter events the poll worker already reads
/// (<see cref="YouTubeLiveChatMessage"/>) into the SAME canonical domain events Twitch EventSub and Kick's
/// webhook ingest publish for the equivalent concept, per <c>supporter-events.md</c> §4.1:
/// <list type="bullet">
/// <item><c>superChatEvent</c> / <c>superStickerEvent</c> → <see cref="CheerEvent"/> (Bits = paid amount
/// in minor currency units)</item>
/// <item><c>newSponsorEvent</c> → <see cref="NewSubscriptionEvent"/></item>
/// <item><c>memberMilestoneChatEvent</c> → <see cref="ResubscriptionEvent"/></item>
/// <item><c>membershipGiftingEvent</c> → <see cref="GiftSubscriptionEvent"/></item>
/// <item><c>giftMembershipReceivedEvent</c> → <see cref="GiftSubscriptionReceivedEvent"/>, and a gifted
/// <see cref="NewSubscriptionEvent"/> through <see cref="TranslateGiftedSubscription"/></item>
/// </list>
/// A plain <c>textMessageEvent</c> translates to <c>null</c>. The caller publishes every result alongside,
/// never instead of, the plain <see cref="Domain.Chat.Events.ChatMessageReceivedEvent"/>.
/// </summary>
public static class YouTubeLiveChatEventTranslator
{
    /// <summary>
    /// The snippet types a viewer sees as a chat line: plain text and the six supporter notices. Every other
    /// type (a deleted line, a ban, a poll, chat ended, members-only mode, any type YouTube adds later) is a
    /// control notice: it never shows in chat, never counts, and never runs a command.
    /// </summary>
    private static readonly HashSet<string> ChatLineTypes =
    [
        "textMessageEvent",
        "superChatEvent",
        "superStickerEvent",
        "newSponsorEvent",
        "memberMilestoneChatEvent",
        "membershipGiftingEvent",
        "giftMembershipReceivedEvent",
    ];

    public static bool IsChatLine(string snippetType) => ChatLineTypes.Contains(snippetType);

    /// <summary>Amount-in-micros to minor currency units (cents): 1,000,000 micros == 1 major unit == 100 minor units.</summary>
    private const ulong MicrosPerMinorUnit = 10_000;

    /// <summary>
    /// <paramref name="stickerAssetResolver"/> resolves a <c>superStickerEvent</c>'s sticker id to OUR OWN
    /// channel asset URL — never the raw CDN URL (stickers are just custom image assets, the same shape a
    /// Voice Trigger's <c>StickerAssetId</c> already takes; see
    /// <see cref="Application.Contracts.YouTube.IYouTubeSuperStickerAssetResolver"/>). It is only ever
    /// consulted for that one branch; every other translation is pure.
    /// </summary>
    public static async Task<IProviderScopedEvent?> TranslateAsync(
        YouTubeLiveChatMessage message,
        Guid tenantId,
        IYouTubeSuperStickerAssetResolver stickerAssetResolver,
        CancellationToken cancellationToken = default,
        string? gifterDisplayName = null
    ) =>
        message.SnippetType switch
        {
            "superChatEvent" when message.SuperChatDetails is { } superChat => new CheerEvent
            {
                BroadcasterId = tenantId,
                Provider = AuthEnums.Platform.YouTube,
                OccurredAt = message.PublishedAt,
                UserId = message.AuthorChannelId,
                UserDisplayName = message.AuthorDisplayName,
                Bits = (int)(superChat.AmountMicros / MicrosPerMinorUnit),
                Message = superChat.UserComment,
                IsAnonymous = false,
                Currency = superChat.Currency,
                AmountDisplay = superChat.AmountDisplayString,
            },

            "superStickerEvent" when message.SuperStickerDetails is { } superSticker =>
                new CheerEvent
                {
                    BroadcasterId = tenantId,
                    Provider = AuthEnums.Platform.YouTube,
                    OccurredAt = message.PublishedAt,
                    UserId = message.AuthorChannelId,
                    UserDisplayName = message.AuthorDisplayName,
                    Bits = (int)(superSticker.AmountMicros / MicrosPerMinorUnit),
                    Message = superSticker.AltText,
                    IsAnonymous = false,
                    Currency = superSticker.Currency,
                    AmountDisplay = superSticker.AmountDisplayString,
                    ImageUrl = await stickerAssetResolver.ResolveAssetUrlAsync(
                        tenantId,
                        superSticker.StickerId,
                        cancellationToken
                    ),
                },

            "newSponsorEvent" when message.NewSponsorDetails is { } newSponsor =>
                new NewSubscriptionEvent
                {
                    BroadcasterId = tenantId,
                    Provider = AuthEnums.Platform.YouTube,
                    OccurredAt = message.PublishedAt,
                    UserId = message.AuthorChannelId,
                    UserDisplayName = message.AuthorDisplayName,
                    Tier = newSponsor.MemberLevelName,
                },

            "memberMilestoneChatEvent" when message.MemberMilestoneChatDetails is { } milestone =>
                new ResubscriptionEvent
                {
                    BroadcasterId = tenantId,
                    Provider = AuthEnums.Platform.YouTube,
                    OccurredAt = message.PublishedAt,
                    UserId = message.AuthorChannelId,
                    UserDisplayName = message.AuthorDisplayName,
                    Tier = milestone.MemberLevelName,
                    CumulativeMonths = (int)milestone.MemberMonth,
                    StreakMonths = null, // YouTube does not report streaks — never invent one.
                    Message = string.IsNullOrEmpty(milestone.UserComment) switch
                    {
                        true => null,
                        false => milestone.UserComment,
                    },
                },

            "membershipGiftingEvent" when message.MembershipGiftingDetails is { } gifting =>
                new GiftSubscriptionEvent
                {
                    BroadcasterId = tenantId,
                    Provider = AuthEnums.Platform.YouTube,
                    OccurredAt = message.PublishedAt,
                    GifterUserId = message.AuthorChannelId,
                    GifterDisplayName = message.AuthorDisplayName,
                    Tier = gifting.GiftMembershipsLevelName,
                    GiftCount = gifting.GiftMembershipsCount,
                    IsAnonymous = false,
                    // YouTube does not enumerate recipients on the gifter's message (unlike Kick).
                    Recipients = [],
                },

            // The notice's author is the moderator who removed the line. YouTube does not name whose line it was.
            "messageDeletedEvent" when message.MessageDeletedDetails is { } deleted =>
                new ChatMessageDeletedEvent
                {
                    BroadcasterId = tenantId,
                    Provider = AuthEnums.Platform.YouTube,
                    OccurredAt = message.PublishedAt,
                    MessageId = deleted.DeletedMessageId,
                    DeletedByUserId = message.AuthorChannelId,
                    TargetUserId = string.Empty,
                },

            "userBannedEvent" when message.UserBannedDetails is { } banned => MapBan(
                message,
                banned,
                tenantId
            ),

            // The recipient's own line. Its CommunityGiftId ties it to the gifter's batch, so the batch is still
            // announced once and the recipient is named, the same as a Twitch gift-bomb recipient.
            "giftMembershipReceivedEvent"
                when message.GiftMembershipReceivedDetails is { } received =>
                new GiftSubscriptionReceivedEvent
                {
                    BroadcasterId = tenantId,
                    Provider = AuthEnums.Platform.YouTube,
                    OccurredAt = message.PublishedAt,
                    RecipientUserId = message.AuthorChannelId,
                    RecipientDisplayName = message.AuthorDisplayName,
                    GifterUserId = received.GifterChannelId,
                    GifterDisplayName = gifterDisplayName ?? received.GifterChannelId,
                    IsAnonymous = false,
                    Tier = received.MemberLevelName,
                    CommunityGiftId = received.AssociatedMembershipGiftingMessageId,
                },

            // "textMessageEvent" (plain chat) and every type with no canonical event.
            _ => null,
        };

    /// <summary>
    /// A gifted membership also makes the recipient a new member, as a Twitch gift makes a gifted
    /// <see cref="NewSubscriptionEvent"/>. Every other message type gives <c>null</c>.
    /// </summary>
    public static NewSubscriptionEvent? TranslateGiftedSubscription(
        YouTubeLiveChatMessage message,
        Guid tenantId
    ) =>
        message.GiftMembershipReceivedDetails switch
        {
            { } received when message.SnippetType == "giftMembershipReceivedEvent" => new()
            {
                BroadcasterId = tenantId,
                Provider = AuthEnums.Platform.YouTube,
                OccurredAt = message.PublishedAt,
                UserId = message.AuthorChannelId,
                UserDisplayName = message.AuthorDisplayName,
                Tier = received.MemberLevelName,
                IsGift = true,
            },
            _ => null,
        };

    /// <summary>A temporary ban is a timeout; a permanent ban is a ban. The notice's author is the moderator.</summary>
    private static IProviderScopedEvent MapBan(
        YouTubeLiveChatMessage message,
        YouTubeUserBannedDetails banned,
        Guid tenantId
    ) =>
        banned switch
        {
            { BanType: "temporary", BanDurationSeconds: { } seconds } => new UserTimedOutEvent
            {
                BroadcasterId = tenantId,
                Provider = AuthEnums.Platform.YouTube,
                OccurredAt = message.PublishedAt,
                TargetUserId = banned.BannedChannelId,
                TargetDisplayName = banned.BannedDisplayName,
                ModeratorUserId = message.AuthorChannelId,
                ModeratorDisplayName = message.AuthorDisplayName,
                DurationSeconds = (int)Math.Min(seconds, int.MaxValue),
            },
            _ => new UserBannedEvent
            {
                BroadcasterId = tenantId,
                Provider = AuthEnums.Platform.YouTube,
                OccurredAt = message.PublishedAt,
                TargetUserId = banned.BannedChannelId,
                TargetDisplayName = banned.BannedDisplayName,
                ModeratorUserId = message.AuthorChannelId,
                ModeratorDisplayName = message.AuthorDisplayName,
            },
        };
}
