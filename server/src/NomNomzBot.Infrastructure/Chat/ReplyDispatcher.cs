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

using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Infrastructure.Platform.Templating.Helpers.Bot;

namespace NomNomzBot.Infrastructure.Chat;

/// <inheritdoc cref="IReplyDispatcher"/>
/// <remarks>
/// The dispatcher opens no sanction scope of its own. It runs in the caller's async context, so a chat write
/// keeps the outbound sanction the caller holds.
/// </remarks>
public sealed class ReplyDispatcher(
    IInboundOriginChatSender originChat,
    IChatProvider chat,
    IChatOverlayLineSender overlay,
    IChannelTwitchBotResolver bots,
    IObsBrowserSourceRecoveryScheduler recovery,
    IChannelGatedEmoteDetector gatedEmotes,
    IBotMessageTagLedger tags,
    ILogger<ReplyDispatcher> logger
) : IReplyDispatcher
{
    public async Task<ReplyOutcome> DispatchAsync(
        ReplyRequest request,
        CancellationToken cancellationToken = default
    )
    {
        bool sentToChat =
            request.Delivery.SendsToChat && await SendToChatAsync(request, cancellationToken);

        if (!request.Delivery.SendsToOverlay)
            return new ReplyOutcome(sentToChat, false, false);

        bool sentToOverlay = await SendToOverlayAsync(request, cancellationToken);
        return new ReplyOutcome(sentToChat, sentToOverlay, !sentToOverlay);
    }

    private async Task<bool> SendToChatAsync(ReplyRequest request, CancellationToken ct)
    {
        ReplyOrigin? origin = request.Origin;
        tags.Tag(
            request.BroadcasterId,
            request.Text,
            new(request.Kind, string.IsNullOrEmpty(origin?.MessageId) ? null : origin.MessageId)
        );
        if (origin is null)
            return await SendOnChannelChatAsync(request, ct);

        if (string.IsNullOrEmpty(origin.MessageId))
            return (
                await originChat.SendMessageAsync(
                    request.BroadcasterId,
                    origin.Provider,
                    request.Text,
                    ct
                )
            ).IsSuccess;

        Result reply = await originChat.SendReplyAsync(
            request.BroadcasterId,
            origin.Provider,
            origin.MessageId,
            request.Text,
            ct
        );
        if (reply.IsSuccess)
            return true;

        ReplyOrMentionPlan fallback = ReplyOrMentionComposer.Compose(
            null,
            ChatMentionName.For(origin.UserDisplayName, origin.UserLogin),
            request.Text
        );
        return (
            await originChat.SendMessageAsync(
                request.BroadcasterId,
                origin.Provider,
                fallback.Message,
                ct
            )
        ).IsSuccess;
    }

    // A channel emote the bot account cannot use shows as plain text from the bot, so that line goes out from
    // the streamer's own account; when that account cannot send, the bot still delivers it.
    private async Task<bool> SendOnChannelChatAsync(ReplyRequest request, CancellationToken ct)
    {
        bool needsStreamerAccount =
            !request.KeepsBotVoice
            && await gatedEmotes.HoldsChannelGatedEmoteAsync(
                request.BroadcasterId,
                request.Text,
                ct
            );
        if (!needsStreamerAccount)
            return await chat.SendMessageAsync(request.BroadcasterId, request.Text, ct);

        if (await chat.SendMessageAsBroadcasterAsync(request.BroadcasterId, request.Text, ct))
            return true;

        logger.LogInformation(
            "Line for channel {BroadcasterId} holds a channel emote the bot cannot use, but the streamer's account could not send it, so the bot sent it",
            request.BroadcasterId
        );
        return await chat.SendMessageAsync(request.BroadcasterId, request.Text, ct);
    }

    private async Task<bool> SendToOverlayAsync(ReplyRequest request, CancellationToken ct)
    {
        ChannelTwitchBot? bot = await bots.ResolveAsync(request.BroadcasterId, ct);
        string text = request.OverlayText ?? request.Text;
        ChatOverlayLine line = new(
            request.BroadcasterId,
            bot?.TwitchUserId ?? request.BroadcasterId.ToString(),
            bot?.Username ?? DbBotIdentityDirectory.FallbackName,
            request.Delivery.Html ? ChatHtmlSanitizer.Sanitize(text, _ => true) : text,
            request.Delivery.Html,
            string.IsNullOrWhiteSpace(request.RequestedBy) ? null : request.RequestedBy,
            request.Delivery.Look
        );

        ChatOverlayDelivery delivery = await overlay.SendAsync(line, ct);
        if (delivery.WasDelivered)
            return true;

        // A browser source that is not connected is an ordinary browser source failure: the recovery pass
        // reloads it when OBS control is active and logs a warning when it is not.
        logger.LogWarning(
            "Reply for channel {BroadcasterId} was meant for the chat overlay, but no chat overlay is open",
            request.BroadcasterId
        );
        recovery.Schedule(request.BroadcasterId);
        return false;
    }
}
