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

using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Domain.Chat.Events;

/// <summary>
/// THE canonical chat fact — published for every chat message the bot ingests on any platform: Twitch
/// (EventSub channel.chat.message) and YouTube (Live Chat poller); <see cref="Provider"/> names the source.
/// This is the HOT PATH event — handlers must be fast, and Twitch-only consumers (command replies,
/// auto-mod enforcement, pronouns, decoration) gate on <see cref="Provider"/>.
/// </summary>
[Event("chat.message", EventVisibility.Public)]
public sealed class ChatMessageReceivedEvent : DomainEventBase, IProviderScopedEvent
{
    /// <summary>The unique id of this chat message.</summary>
    public required string MessageId { get; init; }

    /// <summary>
    /// The platform this message arrived on — <see cref="AuthEnums.Platform"/> key (the vocabulary shared
    /// with <c>Channel.Provider</c> / <c>UserIdentity.Provider</c>). Defaults to Twitch, the dominant source.
    /// </summary>
    public string Provider { get; init; } = AuthEnums.Platform.Twitch;

    // The tenant (channel) id is inherited from DomainEventBase as a Guid. The platform-native broadcaster
    // string id is carried alongside for the send/reply boundary (Twitch: the Helix broadcaster id, passed
    // to IChatProvider; YouTube: the channel id of the streamer's YouTube channel).
    /// <summary>The id of the channel owner on the platform the message came from (a Twitch user id is a number as text).</summary>
    public required string TwitchBroadcasterId { get; init; }

    /// <summary>The id of the viewer who wrote the message on that platform (a Twitch user id is a number as text).</summary>
    public required string UserId { get; init; }

    /// <summary>The name of the viewer as shown in chat.</summary>
    public required string UserDisplayName { get; init; }

    /// <summary>The login name of the viewer, in lowercase.</summary>
    public required string UserLogin { get; init; }

    /// <summary>Raw plain-text content (concatenation of all fragment texts).</summary>
    public required string Message { get; init; }

    /// <summary>
    /// Structured fragments from EventSub: text, emote, cheermote, mention.
    /// Enables inline emote rendering, colored mentions, animated cheermotes.
    /// </summary>
    public required IReadOnlyList<ChatMessageFragment> Fragments { get; init; }

    /// <summary>User's chat color as #RRGGBB hex (or null if unset).</summary>
    public string? ColorHex { get; init; }

    /// <summary>
    /// Message type from EventSub: "text" | "channel_points_highlighted" |
    /// "channel_points_sub_only" | "user_intro" | "power_ups_message_effect" |
    /// "power_ups_gigantified_emote"
    /// </summary>
    public string MessageType { get; init; } = "text";

    /// <summary>
    /// The Message Effect Power-up bought with this message, from EventSub <c>channel_points_animation_id</c>
    /// (for example "simmer", "rainbow-eclipse", "cosmic-abyss"). Kept as Twitch sends it; null when none.
    /// </summary>
    public string? AnimationId { get; init; }

    /// <summary>Parsed badges with their set ID, badge ID, and info field.</summary>
    public required IReadOnlyList<ChatBadge> Badges { get; init; }

    /// <summary>True when the viewer is a subscriber of the channel.</summary>
    public required bool IsSubscriber { get; init; }

    /// <summary>True when the viewer is a VIP of the channel.</summary>
    public required bool IsVip { get; init; }

    /// <summary>True when Twitch's <c>artist-badge</c> is on the message: the channel named the chatter an artist.</summary>
    public bool IsArtist { get; init; }

    /// <summary>True when the viewer is a moderator of the channel.</summary>
    public required bool IsModerator { get; init; }

    /// <summary>True when the viewer is the channel owner.</summary>
    public required bool IsBroadcaster { get; init; }

    /// <summary>True when YouTube marks the author's channel as verified (<c>authorDetails.isVerified</c>); false on every other platform.</summary>
    public bool IsYouTubeChannelVerified { get; init; }

    /// <summary>Bits cheered in this message, or 0.</summary>
    public int Bits { get; init; }

    /// <summary>If this is a reply, the parent message ID.</summary>
    public string? ReplyParentMessageId { get; init; }

    /// <summary>If this is a reply, the first message ID in its thread.</summary>
    public string? ReplyThreadParentMessageId { get; init; }

    /// <summary>The parent reply message text (for display in the UI thread).</summary>
    public string? ReplyParentMessageBody { get; init; }

    /// <summary>Display name of the user being replied to.</summary>
    public string? ReplyParentUserName { get; init; }

    /// <summary>Login of the user being replied to; Twitch prefixes a reply's text with "@" plus this or the display name.</summary>
    public string? ReplyParentUserLogin { get; init; }

    /// <summary>Platform id of the user being replied to; an erasure finds their quoted words by it. Null when the platform does not send it.</summary>
    public string? ReplyParentUserId { get; init; }

    /// <summary>Display name of the user who started the reply thread (Twitch <c>thread_user_name</c>). For a reply to the bot's own answer, this is the viewer the bot answered.</summary>
    public string? ReplyThreadUserName { get; init; }

    /// <summary>The Twitch id of the channel the line came from in shared chat. Empty when it came from this channel.</summary>
    public string? SourceChannelId { get; init; }

    /// <summary>The name of the channel the line came from in shared chat. Empty when it came from this channel.</summary>
    public string? SourceChannelName { get; init; }

    /// <summary>
    /// The badges the chatter wears in the channel they typed in (Twitch <c>source_badges</c>), for display only.
    /// Null when the line was typed here. Never a source for a role, identity or community read: <see cref="Badges"/> is.
    /// </summary>
    public IReadOnlyList<ChatBadge>? SourceBadges { get; init; }

    /// <summary>
    /// Set by the chat filter when it removed this line (delete or hold). Handlers that run later, such as the
    /// command handler, read it and do nothing with a removed line, so the bot never echoes it.
    /// </summary>
    public bool WasFiltered { get; set; }
}
