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

using System.Globalization;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Kick;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Chat.Kick;

/// <summary>
/// The Kick half of the chat seam (BUILD slice 3b-2c, bot-account resolution S-KICK-BOT-ACCOUNT): sends
/// and moderation ride a registered <c>kick_bot</c> connection's own token when one exists, falling back
/// to the STREAMER's own vaulted Kick token otherwise (the self-host bot-identity pattern — the bot chats
/// as the streamer until a dedicated identity is registered). Kick has NATIVE replies (<c>reply_to_message_id</c>) — a reply threads
/// for real, unlike YouTube's degrade-to-send. Timeouts convert the seam's seconds to Kick's MINUTES
/// (ceiling, clamped 1–10080); unban is direct by (broadcaster, user) — no ban-id ledger needed. A
/// tenant without a usable token fails honestly (logged, no API call), surfacing the connect/reauth
/// need instead of pretending.
/// </summary>
public sealed class KickChatPlatform : IChatPlatform
{
    private const int MaxTimeoutMinutes = 10080;

    private readonly IKickAccessTokenProvider _tokens;
    private readonly IKickApiClient _client;
    private readonly ILogger<KickChatPlatform> _logger;

    public KickChatPlatform(
        IKickAccessTokenProvider tokens,
        IKickApiClient client,
        ILogger<KickChatPlatform> logger
    )
    {
        _tokens = tokens;
        _client = client;
        _logger = logger;
    }

    public string Provider => AuthEnums.Platform.Kick;

    public async Task<bool> SendMessageAsync(
        Guid broadcasterId,
        string message,
        CancellationToken cancellationToken = default
    ) => await SendCoreAsync(broadcasterId, message, replyToMessageId: null, cancellationToken);

    // IKickAccessTokenProvider.GetAsync resolves whichever identity (dedicated kick_bot connection, or
    // the streamer's own account) is configured for this channel — there is no forced-owner overload yet
    // to bypass a connected bot account, so this degrades to the same resolved identity as a normal send
    // rather than guaranteeing the broadcaster's own account. Matches every IChatPlatform's contract that
    // an operation a platform cannot fully perform degrades gracefully instead of throwing.
    public async Task<bool> SendMessageAsBroadcasterAsync(
        Guid broadcasterId,
        string message,
        CancellationToken cancellationToken = default
    ) => await SendCoreAsync(broadcasterId, message, replyToMessageId: null, cancellationToken);

    public async Task<bool> SendReplyAsync(
        Guid broadcasterId,
        string replyToMessageId,
        string message,
        CancellationToken cancellationToken = default
    ) => await SendCoreAsync(broadcasterId, message, replyToMessageId, cancellationToken);

    public Task<bool> TimeoutUserAsync(
        Guid broadcasterId,
        string userId,
        int durationSeconds,
        string? reason = null,
        CancellationToken cancellationToken = default
    ) =>
        ModerateAsync(
            broadcasterId,
            userId,
            "timeout",
            (access, target, ct) =>
                _client.TimeoutUserAsync(
                    access.AccessToken,
                    access.BroadcasterUserId,
                    target,
                    ToKickMinutes(durationSeconds),
                    reason,
                    ct
                ),
            cancellationToken
        );

    public Task<bool> BanUserAsync(
        Guid broadcasterId,
        string userId,
        string? reason = null,
        CancellationToken cancellationToken = default
    ) =>
        ModerateAsync(
            broadcasterId,
            userId,
            "ban",
            (access, target, ct) =>
                _client.BanUserAsync(
                    access.AccessToken,
                    access.BroadcasterUserId,
                    target,
                    reason,
                    ct
                ),
            cancellationToken
        );

    public async Task<ChatUnbanOutcome> UnbanUserAsync(
        Guid broadcasterId,
        string userId,
        CancellationToken cancellationToken = default
    )
    {
        if (
            !long.TryParse(
                userId,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out long target
            )
        )
        {
            _logger.LogWarning(
                "Kick unban skipped for {BroadcasterId}: '{UserId}' is not a numeric Kick user id",
                broadcasterId,
                userId
            );
            return ChatUnbanOutcome.Failed;
        }

        KickAccess? access = await _tokens.GetAsync(broadcasterId, cancellationToken);
        if (access is null)
        {
            LogNoToken("unban", broadcasterId);
            return ChatUnbanOutcome.Failed;
        }

        Result result = await _client.UnbanUserAsync(
            access.AccessToken,
            access.BroadcasterUserId,
            target,
            cancellationToken
        );
        if (result.IsSuccess)
            return ChatUnbanOutcome.Success;

        if (result.ErrorCode == "NOT_FOUND")
            return ChatUnbanOutcome.NotFound;

        _logger.LogWarning(
            "Kick unban failed for {UserId} on {BroadcasterId}: {Error} ({Code})",
            userId,
            broadcasterId,
            result.ErrorMessage,
            result.ErrorCode
        );
        return ChatUnbanOutcome.Failed;
    }

    public async Task<bool> DeleteMessageAsync(
        Guid broadcasterId,
        string messageId,
        CancellationToken cancellationToken = default
    )
    {
        KickAccess? access = await _tokens.GetAsync(broadcasterId, cancellationToken);
        if (access is null)
        {
            LogNoToken("delete message", broadcasterId);
            return false;
        }

        Result deleted = await _client.DeleteMessageAsync(
            access.AccessToken,
            messageId,
            cancellationToken
        );
        if (deleted.IsFailure)
            _logger.LogWarning(
                "Kick message delete failed for {BroadcasterId}: {Error} ({Code})",
                broadcasterId,
                deleted.ErrorMessage,
                deleted.ErrorCode
            );
        return deleted.IsSuccess;
    }

    private async Task<bool> SendCoreAsync(
        Guid broadcasterId,
        string message,
        string? replyToMessageId,
        CancellationToken ct
    )
    {
        KickAccess? ownBot = await _tokens.GetOwnBotAsync(broadcasterId, ct);
        KickAccess? access = ownBot ?? await _tokens.GetAsync(broadcasterId, ct);
        if (access is null)
        {
            LogNoToken("send", broadcasterId);
            return false;
        }

        Result<string> sent = await _client.SendMessageAsync(
            access.AccessToken,
            access.BroadcasterUserId,
            message,
            replyToMessageId,
            ownBot is not null,
            ct
        );
        if (sent.IsFailure)
            _logger.LogWarning(
                "Kick send failed for {BroadcasterId}: {Error} ({Code})",
                broadcasterId,
                sent.ErrorMessage,
                sent.ErrorCode
            );
        return sent.IsSuccess;
    }

    private async Task<bool> ModerateAsync(
        Guid broadcasterId,
        string userId,
        string verb,
        Func<KickAccess, long, CancellationToken, Task<Result>> operation,
        CancellationToken ct
    )
    {
        if (
            !long.TryParse(
                userId,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out long target
            )
        )
        {
            _logger.LogWarning(
                "Kick {Verb} skipped for {BroadcasterId}: '{UserId}' is not a numeric Kick user id",
                verb,
                broadcasterId,
                userId
            );
            return false;
        }

        KickAccess? access = await _tokens.GetAsync(broadcasterId, ct);
        if (access is null)
        {
            LogNoToken(verb, broadcasterId);
            return false;
        }

        Result result = await operation(access, target, ct);
        if (result.IsFailure)
            _logger.LogWarning(
                "Kick {Verb} failed for {UserId} on {BroadcasterId}: {Error} ({Code})",
                verb,
                userId,
                broadcasterId,
                result.ErrorMessage,
                result.ErrorCode
            );
        return result.IsSuccess;
    }

    /// <summary>Seam seconds → Kick minutes: ceiling so a 30s timeout is 1 minute (never 0 = permanent
    /// at some platforms), clamped to Kick's 1–10080 range.</summary>
    internal static int ToKickMinutes(int durationSeconds) =>
        Math.Clamp((int)Math.Ceiling(durationSeconds / 60.0), 1, MaxTimeoutMinutes);

    private void LogNoToken(string verb, Guid broadcasterId) =>
        _logger.LogWarning(
            "Kick {Verb} failed for {BroadcasterId}: no usable Kick token (connect/reauth needed)",
            verb,
            broadcasterId
        );
}
