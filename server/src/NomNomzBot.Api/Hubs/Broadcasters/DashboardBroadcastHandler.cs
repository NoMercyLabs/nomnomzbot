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
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Decoration;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>
/// Listens to ChatMessageReceivedEvent and broadcasts the rich decorated
/// message to all dashboard/overlay clients subscribed to that channel group.
/// Runs the chat-decoration pipeline first so emotes (Twitch + BTTV/FFZ/7TV) carry render-ready urls.
/// </summary>
public sealed class ChatMessageBroadcastHandler
    : IEventHandler<ChatMessageReceivedEvent>,
        IEventHandler<RelayedChatMessageReceivedEvent>,
        IEventHandler<HeldChatLineReplayedEvent>,
        IEventHandler<BotChatLineReceivedEvent>,
        IOnboardingExemptHandler
{
    // Whose line it is decides where it goes: only a viewer's line reaches an overlay or carries hints.
    private enum LineSource
    {
        Viewer,
        Relayed,
        Bot,
    }

    private readonly IDashboardNotifier _notifier;
    private readonly IChatMessageDecorator _decorator;
    private readonly IHubUserEnricher _enricher;
    private readonly ISevenTvUserPaintResolver _paintResolver;
    private readonly IWidgetNotifier _widgets;
    private readonly IApplicationDbContext _db;
    private readonly TimeProvider _timeProvider;
    private readonly IChannelRegistry _registry;
    private readonly IChatHintService _hints;
    private readonly IHeldTextService? _heldText;
    private readonly IRetractedChatRegistry? _retracted;
    private readonly IBotMessageTagLedger? _tags;

    public ChatMessageBroadcastHandler(
        IDashboardNotifier notifier,
        IChatMessageDecorator decorator,
        IHubUserEnricher enricher,
        ISevenTvUserPaintResolver paintResolver,
        IWidgetNotifier widgets,
        IApplicationDbContext db,
        TimeProvider timeProvider,
        IChannelRegistry registry,
        IChatHintService hints,
        IHeldTextService? heldText = null,
        IRetractedChatRegistry? retracted = null,
        IBotMessageTagLedger? tags = null
    )
    {
        _tags = tags;
        _retracted = retracted;
        _hints = hints;
        _notifier = notifier;
        _decorator = decorator;
        _enricher = enricher;
        _paintResolver = paintResolver;
        _widgets = widgets;
        _db = db;
        _timeProvider = timeProvider;
        _registry = registry;
        _heldText = heldText;
    }

    public Task HandleAsync(ChatMessageReceivedEvent evt, CancellationToken ct = default) =>
        BroadcastAsync(evt, LineSource.Viewer, ct);

    // A relayed line reaches the dashboard chat only, typed as relayed: no command flag, no first-message
    // hints, and never an overlay, so a combined chat on stream does not show the same line twice.
    public Task HandleAsync(RelayedChatMessageReceivedEvent evt, CancellationToken ct = default) =>
        BroadcastAsync(evt.Line, LineSource.Relayed, ct);

    // The bot's own line reaches the dashboard chat only: an overlay never showed it, and it is no command.
    public Task HandleAsync(BotChatLineReceivedEvent evt, CancellationToken ct = default) =>
        BroadcastAsync(evt.Line, LineSource.Bot, ct);

    // An approved held line reaches the open dashboard chat the way a normal line does.
    public Task HandleAsync(HeldChatLineReplayedEvent evt, CancellationToken ct = default) =>
        BroadcastAsync(evt.Line, LineSource.Viewer, ct);

    private async Task BroadcastAsync(
        ChatMessageReceivedEvent evt,
        LineSource source,
        CancellationToken ct
    )
    {
        bool fromViewer = source == LineSource.Viewer;
        bool fromBot = source == LineSource.Bot;
        if (!fromBot && _heldText is not null && await _heldText.IsLineHeldAsync(evt, ct))
            return;

        // One resolution for the chatter's role (Lead Moderator included) — the same mapping the command gate uses.
        string userType = ChatRole.ToToken(
            ChatRole.Resolve(
                evt.IsBroadcaster,
                evt.IsModerator,
                evt.IsVip,
                evt.IsSubscriber,
                evt.Badges
            )
        );

        // Decoration (Twitch/BTTV/FFZ/7TV emote + badge lookups) and enrichment (avatar/pronouns) are
        // keyed by Twitch ids — for other platforms the raw fragments already ARE the render shape, and
        // running the adapters would fire lookups against foreign ids for nothing.
        bool isTwitch = evt.Provider == AuthEnums.Platform.Twitch;

        IReadOnlyList<ChatFragmentDto> fragments;
        IReadOnlyList<ChatBadgeDto> badges;
        IReadOnlyList<ChatBadgeDto>? sourceBadges = null;
        string? sourceAvatarUrl = null;
        HubUserEnrichment? enrichment = null;
        ChatPaintDto? paint = null;
        if (isTwitch)
        {
            DecoratedChatMessage decorated = await _decorator.DecorateAsync(evt, ct);
            enrichment = await _enricher.EnrichAsync(
                evt.BroadcasterId,
                evt.Provider,
                evt.UserId,
                ct
            );
            // 7TV paints are a Twitch-side cosmetic (there is no Kick/YouTube equivalent yet), so this only
            // runs on the same branch that already keys everything else off the chatter's Twitch id.
            paint = MapPaint(await _paintResolver.ResolveAsync(evt.UserId, ct));
            fragments = [.. decorated.Fragments.Select(ChatFragmentMapper.MapFragment)];
            badges = [.. decorated.Badges.Select(ChatFragmentMapper.MapBadge)];
            sourceBadges = decorated.SourceBadges?.Select(ChatFragmentMapper.MapBadge).ToList();
            sourceAvatarUrl = await ResolveSourceAvatarAsync(evt, ct);
        }
        else
        {
            // Badge images resolve from the cached Helix badge sets — no non-Twitch source exists, and the
            // role flags below already carry the chatter's standing (owner/mod/member) to the UI.
            fragments = [.. evt.Fragments.Select(ChatFragmentMapper.MapFragment)];
            badges = [];
        }

        BotMessageTag? tag = fromBot switch
        {
            true => BotMessageTag.OrNeedToKnow(_tags?.Find(evt.BroadcasterId, evt.Message)),
            false => null,
        };
        DashboardChatMessageDto dto = new(
            Id: evt.MessageId,
            ChannelId: evt.BroadcasterId.ToString(),
            UserId: evt.UserId,
            DisplayName: evt.UserDisplayName,
            Username: evt.UserLogin,
            Message: evt.Message,
            Fragments: fragments,
            UserType: userType,
            IsSubscriber: evt.IsSubscriber,
            IsVip: evt.IsVip,
            IsModerator: evt.IsModerator,
            IsBroadcaster: evt.IsBroadcaster,
            IsCheer: evt.Bits > 0,
            IsCommand: fromViewer && IsCommandMessage(evt.BroadcasterId, evt.Message),
            Badges: badges,
            BitsAmount: evt.Bits,
            Color: evt.ColorHex,
            MessageType: source switch
            {
                LineSource.Relayed => RelayedChatMessageReceivedEvent.RelayedMessageType,
                _ => evt.MessageType,
            },
            AnimationId: evt.AnimationId,
            ReplyToMessageId: evt.ReplyParentMessageId,
            ReplyThreadParentMessageId: evt.ReplyThreadParentMessageId,
            ReplyParentMessageBody: evt.ReplyParentMessageBody,
            ReplyParentUserName: evt.ReplyParentUserName,
            Timestamp: _timeProvider.GetUtcNow().ToString("O"),
            AvatarUrl: enrichment?.AvatarUrl,
            Pronouns: enrichment?.Pronouns,
            Provider: evt.Provider,
            Paint: paint,
            IsArtist: evt.IsArtist,
            Hints: fromViewer switch
            {
                true => await ResolveHintsAsync(evt, ct),
                false => null,
            },
            SourceChannelId: evt.SourceChannelId,
            SourceChannelName: evt.SourceChannelName,
            SourceBadges: sourceBadges,
            SourceChannelAvatarUrl: sourceAvatarUrl,
            BotReplyKind: tag?.Kind,
            AnswersMessageId: tag?.AnswersMessageId
        );

        await _notifier.SendChatMessageAsync(evt.BroadcasterId.ToString(), dto, ct);
        if (!fromViewer)
            return;

        // The line was removed (deleted, its chatter banned or purged, chat cleared) while it was still being
        // decorated or while a moderation handler ran ahead of this one: its removal notice already reached the
        // overlay, so pushing the line now would leave it on screen for good. Moderators still got it above.
        if (
            _retracted?.IsRetracted(
                evt.BroadcasterId,
                evt.MessageId,
                evt.Provider,
                evt.UserId,
                evt.OccurredAt
            ) == true
        )
            return;

        // Hints are for the streamer's and moderators' dashboard only: an OBS browser source is a public link, and
        // a viewer must never see how the streamer's tools mark a chatter.
        DashboardChatMessageDto publicDto = dto with
        {
            Hints = null,
        };

        // Overlays (OBS browser sources) subscribe to the generic overlay feed, which otherwise carries the
        // RAW journaled ChatMessageReceivedEvent — a receive-side event with none of the render data a chat
        // widget needs (resolved emote/badge image urls, structured fragments, colour, avatar, pronouns). Push
        // the SAME decorated dto the dashboard gets, as a clean "ChatMessage" overlay event, so a widget can
        // build a fully-styled bubble. OverlayEventFilter drops the raw duplicate so the widget sees only this.
        await _widgets.BroadcastOverlayEventAsync(
            evt.BroadcasterId.ToString(),
            new("ChatMessage", JsonSerializer.Serialize(publicDto, OverlayWireJson.Options)),
            ct
        );

        // Authored widgets (chat_box / emote_wall) live in a sandboxed iframe, and the overlay host page
        // forwards ONLY WidgetEvent frames into it — the generic feed push above never reaches them. Route
        // the SAME decorated dto through the shared subscription-matched dispatch, so chat volume only hits
        // widgets whose EventSubscriptions declare "ChatMessage"; everything else stays quiet.
        await WidgetAlertDispatch.RouteAsync(
            _db,
            _widgets,
            evt.BroadcasterId,
            "ChatMessage",
            publicDto,
            // Never routes to the alert queue — chat volume is excluded from CaptureAsync already; it was
            // never a candidate for the on-air alert queue either.
            excludeWidgetId: null,
            // Same convergent id TwitchChannelEventLogProjection keys its "channel.chat.message" row by.
            evt.EventId.ToString(),
            ct
        );
    }

    // The source channel is a Twitch user too, so its avatar comes from the same enrichment as a chatter's.
    private async Task<string?> ResolveSourceAvatarAsync(
        ChatMessageReceivedEvent evt,
        CancellationToken ct
    )
    {
        if (string.IsNullOrEmpty(evt.SourceChannelId))
            return null;

        HubUserEnrichment? source = await _enricher.EnrichAsync(
            evt.BroadcasterId,
            AuthEnums.Platform.Twitch,
            evt.SourceChannelId,
            ct
        );

        return source?.AvatarUrl;
    }

    // The live line's hints come from the same service as history, so the two always agree. A failed lookup must
    // never cost the chat line itself, so it degrades to "no hints".
    private async Task<ChatHintsDto?> ResolveHintsAsync(
        ChatMessageReceivedEvent evt,
        CancellationToken ct
    )
    {
        ChannelContext? ctx = _registry.Get(evt.BroadcasterId);
        try
        {
            IReadOnlyDictionary<string, ChatHints> hints = await _hints.ResolveAsync(
                evt.BroadcasterId,
                ctx?.Timezone,
                [
                    new(
                        evt.MessageId,
                        evt.Provider,
                        evt.UserId,
                        evt.OccurredAt.UtcDateTime,
                        ctx is { IsLive: true } ? ctx.LastStreamStartedAt?.UtcDateTime : null
                    ),
                ],
                ct
            );

            return hints.TryGetValue(evt.MessageId, out ChatHints? found) switch
            {
                true => ChatHintsDto.From(found),
                false => null,
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    // Same channel-wide prefix ChatMessageHandler's hot-path command parse checks (Channel.CommandPrefix,
    // default "!") — was hardcoded false here, so chat_box.vue's hideCommands fell back to a literal "!"
    // check that missed every channel running a custom prefix.
    private bool IsCommandMessage(Guid broadcasterId, string message) =>
        !string.IsNullOrEmpty(message)
        && message.StartsWith(
            _registry.Get(broadcasterId)?.CommandPrefix ?? "!",
            StringComparison.Ordinal
        );

    // null in, null out — a viewer wearing no paint must produce no Paint object on the wire (never an empty
    // one), so a widget can key its styling off "is this field present" without inspecting every sub-field.
    private static ChatPaintDto? MapPaint(ChatPaint? paint) =>
        (paint is null) switch
        {
            true => null,
            false => new ChatPaintDto(
                paint.Id,
                paint.Name,
                paint.BackgroundImage,
                paint.Color,
                paint.TextShadow,
                paint.IsImageOnly
            ),
        };
}
