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
using NomNomzBot.Application.Abstractions.Transport;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;

namespace NomNomzBot.Infrastructure.Chat;

/// <summary>
/// Sends chat AS THE LOGGED-IN OPERATOR (chat-client.md §3.3). It resolves the operator's own Twitch user id for
/// the <c>sender_id</c> and rides the operator token via <see cref="TwitchHelixAuth.Operator"/> (the transport
/// resolves it from <c>OperatorUserId</c>), targeting the tenant's Twitch channel. Both ids come from the
/// canonical <see cref="ITwitchIdentityResolver"/> (Guid → Twitch string id), keeping the hard invariant that
/// Twitch never receives a Guid. This is the composer's send path; the bot's
/// <see cref="Domain.Chat.Interfaces.IChatProvider"/> stays the automation/announcement path.
/// </summary>
public sealed class OperatorChatSender : IOperatorChatSender
{
    private readonly ITwitchHelixTransport _transport;
    private readonly ITwitchIdentityResolver _identity;
    private readonly ITwitchTokenResolver _tokens;
    private readonly ILogger<OperatorChatSender> _logger;

    public OperatorChatSender(
        ITwitchHelixTransport transport,
        ITwitchIdentityResolver identity,
        ITwitchTokenResolver tokens,
        ILogger<OperatorChatSender> logger
    )
    {
        _transport = transport;
        _identity = identity;
        _tokens = tokens;
        _logger = logger;
    }

    public async Task<Result<string>> SendAsUserAsync(
        Guid operatorUserId,
        Guid broadcasterId,
        string message,
        string? replyToMessageId,
        CancellationToken ct = default
    )
    {
        string? targetChannelId = await _identity.GetTwitchChannelIdAsync(broadcasterId, ct);
        if (targetChannelId is null)
        {
            _logger.LogWarning(
                "OperatorChatSender: no Twitch channel id for tenant {BroadcasterId}, skipping",
                broadcasterId
            );
            return Result.Failure<string>(
                "Channel is not known locally.",
                TwitchErrorCodes.NotFound
            );
        }

        return await SendToTwitchChannelAsync(
            operatorUserId,
            targetChannelId,
            message,
            replyToMessageId,
            ct
        );
    }

    public async Task<Result<string>> SendToTwitchChannelAsync(
        Guid operatorUserId,
        string targetChannelId,
        string message,
        string? replyToMessageId,
        CancellationToken ct = default
    )
    {
        // sender_id is the operator's OWN Twitch account id (Users.TwitchUserId) — the same account whose token
        // the transport resolves for Auth.Operator, so Twitch accepts the send as that user.
        string? senderId = await _identity.GetTwitchUserIdAsync(operatorUserId, ct);
        if (string.IsNullOrEmpty(senderId))
        {
            return Result.Failure<string>(
                "You have no linked Twitch identity to send as.",
                TwitchErrorCodes.NoToken
            );
        }

        if (!await _tokens.HasUserScopeAsync(operatorUserId, TwitchScopes.UserWriteChat, ct))
        {
            return Result.Failure<string>(
                $"Missing required scope '{TwitchScopes.UserWriteChat}'.",
                TwitchErrorCodes.MissingScope
            );
        }

        TwitchHelixRequest request = new(
            HttpMethod.Post,
            "chat/messages",
            TwitchHelixAuth.Operator,
            Body: new
            {
                BroadcasterId = targetChannelId,
                SenderId = senderId,
                Message = message,
                ReplyParentMessageId = replyToMessageId,
            },
            Priority: TwitchCallPriority.UserInteractive,
            OperatorUserId: operatorUserId,
            OperatorScope: TwitchScopes.UserWriteChat
        );

        Result<HelixSentChatMessage> result =
            await _transport.SendWithResultAsync<HelixSentChatMessage>(request, ct);
        Result<string> sent = result.IsSuccess switch
        {
            true => Outcome(result.Value),
            false => Result.Failure<string>(
                result.ErrorMessage,
                result.ErrorCode,
                result.ErrorDetail,
                result.ErrorData
            ),
        };
        if (sent.IsFailure)
        {
            _logger.LogWarning(
                "OperatorChatSender: send by {OperatorUserId} to {BroadcasterId} failed: {Error}",
                operatorUserId,
                targetChannelId,
                sent.ErrorMessage
            );
        }

        return sent;
    }

    // Twitch answers 200 for a message it then drops (AutoMod hold, slow mode, duplicate); that is no send.
    private static Result<string> Outcome(HelixSentChatMessage answer) =>
        answer switch
        {
            { IsSent: true, MessageId: { } messageId } => Result.Success(messageId),
            { DropReason: { } drop } => Result.Failure<string>(drop.Message, drop.Code),
            _ => Result.Failure<string>(
                "Twitch did not send the message.",
                TwitchErrorCodes.TwitchError
            ),
        };
}
