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

using NomNomzBot.Application.Chat.Services;

namespace NomNomzBot.Api.Hubs.Dtos;

/// <summary>
/// Rich chat message DTO sent to dashboard/overlay clients via SignalR. Includes structured fragments for
/// inline emote, mention, and cheermote rendering; field names match the frontend ChatMessagePayload type
/// exactly. <c>Message</c> is the raw plain-text fallback for clients that don't render fragments;
/// <c>Fragments</c> are the structured text/emote/cheermote/mention pieces; <c>UserType</c> is the derived
/// role (broadcaster | moderator | vip | subscriber | viewer); <c>Color</c> is the user's chat color
/// (#RRGGBB); <c>MessageType</c> is text | channel_points_highlighted | channel_points_sub_only | user_intro;
/// <c>AvatarUrl</c> and <c>Pronouns</c> are additive hub-broadcast-layer enrichment (<c>IHubUserEnricher</c>),
/// null when unavailable.
/// </summary>
public record DashboardChatMessageDto(
    string Id,
    string ChannelId,
    string UserId,
    string DisplayName,
    string Username,
    string Message,
    IReadOnlyList<ChatFragmentDto> Fragments,
    string UserType,
    bool IsSubscriber,
    bool IsVip,
    bool IsModerator,
    bool IsBroadcaster,
    bool IsCheer,
    bool IsCommand,
    IReadOnlyList<ChatBadgeDto> Badges,
    int BitsAmount,
    string? Color,
    string MessageType,
    string? ReplyToMessageId,
    string? ReplyParentMessageBody,
    string? ReplyParentUserName,
    string Timestamp,
    string? ReplyThreadParentMessageId = null,
    string? AvatarUrl = null,
    string? Pronouns = null,
    // The platform the message arrived on (twitch | kick | youtube) — lets a merged multi-platform chat
    // feed label each line by source. Defaults to twitch (the dominant provider and stored-history default,
    // since ChatMessage has no per-row provider column yet).
    string Provider = "twitch",
    // The chatter's 7TV name-theme paint, already flattened to CSS — null when they wear none, 7TV does not
    // know them, or the lookup failed. A widget applies it to the name/backdrop it renders for this chatter;
    // absent (not an empty object) so a viewer with no paint produces no style attribute at all.
    ChatPaintDto? Paint = null,
    // True when Twitch's artist-badge is on the message (the channel named this chatter an artist).
    bool IsArtist = false,
    // Set only on a bot overlay line (MessageType overlay_line): who asked for it and how to draw it. Null on every
    // ordinary chat message, so no other widget or client sees a change.
    OverlayLineDto? OverlayLine = null,
    // The facts a chat client turns into hints on the line (first message ever / of the day / of the stream, and
    // when the account was made). Null when they could not be worked out, so no other client sees a change.
    ChatHintsDto? Hints = null,
    string Kind = "message",
    string? NoticeType = null,
    string? SystemText = null,
    string? AnnouncementColor = null,
    string? SourceChannelId = null,
    string? SourceChannelName = null,
    string? SubTier = null,
    int? CumulativeMonths = null,
    int? GiftCount = null,
    int? RaidViewerCount = null,
    string? RecipientUserId = null,
    string? RecipientDisplayName = null,
    string? HeldStatus = null,
    string? Removed = null,
    // Shared chat only: the badges the chatter wears in the channel they typed in, for display. Null for a line typed
    // here. Never read for a role or identity: Badges is the only source for those.
    IReadOnlyList<ChatBadgeDto>? SourceBadges = null,
    // Shared chat only: the avatar of the channel the line came from, null when that channel has no known avatar.
    string? SourceChannelAvatarUrl = null,
    // The Message Effect Power-up bought with this message (simmer | rainbow-eclipse | cosmic-abyss, or any other
    // name Twitch sends), so a client can play it. Null on a message without one.
    string? AnimationId = null,
    // Bot line only: need_to_know or fun, as the source that made the line set it. Null for any other line; a bot
    // line with no kind counts as need_to_know.
    string? BotReplyKind = null,
    // Bot line only: the id of the chat message it answers, so a client can draw it inside that message's command line.
    string? AnswersMessageId = null,
    // Command message only (history): what the run did. Live, the same shape arrives with the command-executed event.
    CommandOutcomeDto? CommandOutcome = null,
    // History only, Kind "event": the channel event this line tells. Live, the client builds the same line from
    // the ChannelEvent push.
    ChatEventDto? Event = null,
    // History only, MessageType "redemption": the reward or Power-up this line tells.
    ChatRedemptionDto? Redemption = null
);

/// <summary>
/// A channel event as a chat line. <c>Type</c> is the live event name (<c>follow</c>, <c>hype_train_begin</c>);
/// <c>Amount</c> is its headline number (bits, viewers, level, subs given, seconds of ads, goal amount).
/// <c>AmountDisplay</c> is the price of a Super Chat or Super Sticker, <c>ImageUrl</c> the picture of the sticker.
/// </summary>
public record ChatEventDto(
    string Type,
    int? Amount = null,
    string? Title = null,
    string? Tier = null,
    int? Months = null,
    string? AmountDisplay = null,
    string? ImageUrl = null
);

/// <summary>
/// A redemption as a chat line. <c>Kind</c> is reward | automatic_reward | power_up | custom_power_up;
/// <c>CostUnit</c> is channel_points | bits.
/// </summary>
public record ChatRedemptionDto(string Kind, string Title, int Cost, string CostUnit);

/// <summary>
/// The facts behind a chat line's hints. The client decides what each one looks like and whether it shows, so a
/// threshold such as "account younger than N days" is never baked in here. <c>AccountCreatedAt</c> is an ISO 8601
/// UTC time, null when the platform account date is unknown.
/// </summary>
public record ChatHintsDto(
    bool FirstEver,
    bool FirstOfDay,
    bool FirstOfStream,
    string? AccountCreatedAt
)
{
    public static ChatHintsDto From(ChatHints hints) =>
        new(
            hints.FirstEver,
            hints.FirstOfDay,
            hints.FirstOfStream,
            hints.AccountCreatedAtUtc switch
            {
                { } created => DateTime.SpecifyKind(created, DateTimeKind.Utc).ToString("O"),
                _ => null,
            }
        );
}

/// <summary>
/// What a chat widget needs to draw a bot overlay line beyond its text: the viewer who asked for it (drawn as
/// "requested by ...", like the song request card; the line is never shown under the viewer's name) and the look
/// the channel chose. A null look value means the widget's default for that part.
/// </summary>
/// <param name="RequestedBy">The display name of the viewer who triggered the reply; null when nobody did.</param>
/// <param name="Highlight">A design token name (primary | success | warning | destructive); null = the widget accent.</param>
/// <param name="Size">normal | large.</param>
/// <param name="DurationSeconds">How long the line stays before it fades; null = the widget's own show time.</param>
public record OverlayLineDto(
    string? RequestedBy,
    string? Highlight,
    string Size,
    int? DurationSeconds
);

/// <summary>
/// A 7TV paint, already flattened to the CSS a widget applies directly — the wire mirror of
/// <see cref="NomNomzBot.Domain.Chat.ValueObjects.ChatPaint"/> (chat-decoration spec, 7TV paint theming).
/// </summary>
public record ChatPaintDto(
    string Id,
    string Name,
    string? BackgroundImage,
    string? Color,
    string? TextShadow,
    bool IsImageOnly
);

/// <summary>A single fragment of a chat message: text | emote | cheermote | mention | link | gif.</summary>
public record ChatFragmentDto(
    string Type,
    string Text,
    ChatEmoteDto? Emote,
    ChatCheermoteDto? Cheermote,
    ChatMentionDto? Mention,
    string? LinkUrl,
    ChatLinkPreviewDto? LinkPreview,
    ChatGifDto? Gif = null
);

/// <summary>
/// Twitch's native chat GIF fragment data (GIPHY-backed, Tier 2+ subscriber feature): the wire payload already
/// carries a directly-fetchable url, so — unlike emotes/cheermotes/badges — there is no separate resolve step.
/// </summary>
public record ChatGifDto(string GifId, string Url);

/// <summary>OpenGraph link-preview data (chat-decoration spec §3.5); fields are null when the page exposes no tags.</summary>
public record ChatLinkPreviewDto(string Host, string? Title, string? Description, string? ImageUrl);

/// <summary>
/// Emote fragment data — the unified, render-ready shape covering Twitch and third-party (BTTV/FFZ/7TV) emotes
/// (chat-decoration spec §4). <c>Urls</c> is scale-keyed ("1"/"2"/"3"); <c>Provider</c> is the source network.
/// <c>StaticUrls</c> holds the still image per scale for reduced motion; a non-animated emote repeats <c>Urls</c>.
/// </summary>
public record ChatEmoteDto(
    string Id,
    string? SetId,
    string Format,
    string Provider,
    IReadOnlyDictionary<string, string> Urls,
    bool Animated,
    bool ZeroWidth,
    string Code = "",
    string? Type = null,
    int? Tier = null,
    ChatEmoteOwnerDto? Owner = null,
    ChatEmoteOwnerDto? Artist = null,
    IReadOnlyDictionary<string, string>? StaticUrls = null
);

/// <summary>
/// Who owns an emote: the channel for a Twitch emote, the uploader for a 7TV, BTTV or FFZ emote. A field the
/// provider or cache does not have is null.
/// </summary>
public record ChatEmoteOwnerDto(string? Id, string? Login, string? DisplayName, string? ProfileUrl);

/// <summary>
/// Cheermote fragment data — the raw prefix/bits/tier plus the resolved tier image (chat-decoration spec §3.4):
/// scale-keyed <c>Urls</c>, whether animated, and the tier <c>ColorHex</c>. The image fields are null/empty until the
/// channel's cheermotes are warmed in cache.
/// </summary>
public record ChatCheermoteDto(
    string Prefix,
    int Bits,
    int Tier,
    IReadOnlyDictionary<string, string>? Urls,
    bool Animated,
    string? ColorHex
);

/// <summary>
/// Mention fragment data (@user) plus the mentioned user's last-seen chat colour as #RRGGBB (chat-decoration spec §3.1),
/// or null when that user has not been seen recently.
/// </summary>
public record ChatMentionDto(string UserId, string Username, string DisplayName, string? Color);

/// <summary>
/// A chat badge (subscriber, moderator, etc.) resolved to its scale-keyed image urls ("1"/"2"/"4") from the cached
/// Helix badge sets (chat-decoration spec §3.3). <c>Urls</c> is empty when the badge set is not yet warmed in cache.
/// </summary>
public record ChatBadgeDto(
    string SetId,
    string Id,
    string? Info,
    IReadOnlyDictionary<string, string> Urls
);
