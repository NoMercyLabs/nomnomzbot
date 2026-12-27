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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Kick;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Moderation;

namespace NomNomzBot.Infrastructure.Chat.Kick;

/// <summary>
/// The Kick half of the chat seam. A bot line goes out in the voice the streamer chose
/// (<see cref="ChannelVoices.ReadOnKickAsync"/>); when that voice cannot speak, nothing is sent, never the
/// same line under another name. Moderation always uses the streamer's own account. Kick has native replies
/// (<c>reply_to_message_id</c>). Timeouts convert the seam's seconds to Kick's minutes (rounded up, 1–10080).
/// Without a usable token there is no API call, only a log line.
/// </summary>
public sealed class KickChatPlatform : IChatPlatform
{
    private const int MaxTimeoutMinutes = 10080;

    /// <summary>Kick does not tell the name of the app's bot, so a refusal names the product.</summary>
    private const string SharedBotName = "NomNomzBot";

    private readonly IKickAccessTokenProvider _tokens;
    private readonly IKickApiClient _client;
    private readonly IApplicationDbContext _db;
    private readonly IBotChatSendRefusalReporter _refusals;
    private readonly KickSentLines _sentLines;
    private readonly IBotModerationMarks _marks;
    private readonly ICurrentUserService _currentUser;
    private readonly ILogger<KickChatPlatform> _logger;

    public KickChatPlatform(
        IKickAccessTokenProvider tokens,
        IKickApiClient client,
        IApplicationDbContext db,
        IBotChatSendRefusalReporter refusals,
        KickSentLines sentLines,
        IBotModerationMarks marks,
        ICurrentUserService currentUser,
        ILogger<KickChatPlatform> logger
    )
    {
        _marks = marks;
        _currentUser = currentUser;
        _sentLines = sentLines;
        _db = db;
        _refusals = refusals;
        _tokens = tokens;
        _client = client;
        _logger = logger;
    }

    public string Provider => AuthEnums.Platform.Kick;

    public async Task<bool> SendMessageAsync(
        Guid broadcasterId,
        string message,
        CancellationToken cancellationToken = default
    ) => await SendAsBotAsync(broadcasterId, message, replyToMessageId: null, cancellationToken);

    public async Task<bool> SendMessageAsBroadcasterAsync(
        Guid broadcasterId,
        string message,
        CancellationToken cancellationToken = default
    )
    {
        const string streamer = AuthEnums.BotChoice.Streamer;
        Result sent = await SendAsync(
            broadcasterId,
            streamer,
            message,
            replyToMessageId: null,
            cancellationToken
        );
        // While a bot speaks here, this line says nothing about that bot.
        string? voice = await ChannelVoices.ReadOnKickAsync(_db, broadcasterId, cancellationToken);
        if (voice == streamer)
            await ReportAsync(broadcasterId, voice, sent, cancellationToken);
        return sent.IsSuccess;
    }

    public async Task<bool> SendReplyAsync(
        Guid broadcasterId,
        string replyToMessageId,
        string message,
        CancellationToken cancellationToken = default
    ) => await SendAsBotAsync(broadcasterId, message, replyToMessageId, cancellationToken);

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
            BotModerationActions.Timeout,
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
            BotModerationActions.Ban,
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

    /// <summary>Sends a bot line in the voice of this channel.</summary>
    private async Task<bool> SendAsBotAsync(
        Guid broadcasterId,
        string message,
        string? replyToMessageId,
        CancellationToken ct
    )
    {
        string? voice = await ChannelVoices.ReadOnKickAsync(_db, broadcasterId, ct);
        if (voice is null)
        {
            _logger.LogInformation(
                "Kick send skipped for {BroadcasterId}: the streamer did not choose who speaks",
                broadcasterId
            );
            return false;
        }

        Result sent = await SendAsync(broadcasterId, voice, message, replyToMessageId, ct);
        await ReportAsync(broadcasterId, voice, sent, ct);
        return sent.IsSuccess;
    }

    /// <summary>
    /// A refusal by Kick goes to the channel's action-required inbox and a delivery clears it; any other
    /// failure says nothing about the place of this voice in the channel.
    /// </summary>
    private async Task ReportAsync(
        Guid broadcasterId,
        string voice,
        Result sent,
        CancellationToken ct
    )
    {
        if (sent.IsSuccess)
            await _refusals.ReportDeliveredAsync(broadcasterId, ct);
        else if (sent.ErrorDetail == KickErrorDetails.Forbidden)
            await _refusals.ReportRefusedAsync(
                broadcasterId,
                await VoiceNameAsync(broadcasterId, voice, ct),
                ct
            );
    }

    private async Task<Result> SendAsync(
        Guid broadcasterId,
        string voice,
        string message,
        string? replyToMessageId,
        CancellationToken ct
    )
    {
        KickAccess? access = voice switch
        {
            AuthEnums.BotChoice.Own => await _tokens.GetOwnBotAsync(broadcasterId, ct),
            _ => await _tokens.GetAsync(broadcasterId, ct),
        };
        if (access is null)
        {
            LogNoToken("send", broadcasterId);
            return Result.Failure("No usable Kick token for this voice.", "MISSING_SCOPE");
        }

        KickChatSender sender = voice switch
        {
            AuthEnums.BotChoice.Shared => KickChatSender.AppBot,
            _ => KickChatSender.Account,
        };
        using KickSend line = _sentLines.Begin(broadcasterId, message, sender);
        Result<string> sent = await _client.SendMessageAsync(
            access.AccessToken,
            access.BroadcasterUserId,
            sender,
            message,
            replyToMessageId,
            ct
        );
        line.Complete(sent);
        if (sent.IsFailure)
            _logger.LogWarning(
                "Kick send as {Voice} failed for {BroadcasterId}: {Error} ({Code})",
                voice,
                broadcasterId,
                sent.ErrorMessage,
                sent.ErrorCode
            );
        return sent;
    }

    private async Task<string> VoiceNameAsync(
        Guid broadcasterId,
        string voice,
        CancellationToken ct
    )
    {
        string? name = voice switch
        {
            AuthEnums.BotChoice.Own => (
                await KickConnections.OwnBotAsync(_db, broadcasterId, ct)
            )?.ProviderAccountName,
            AuthEnums.BotChoice.Streamer => await _db
                .Channels.Where(channel => channel.Id == broadcasterId)
                .Select(channel => channel.Name)
                .FirstOrDefaultAsync(ct),
            _ => null,
        };
        return name ?? SharedBotName;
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
        // Kick signs the action with the streamer's name, so only the mark tells a bot action apart. A Kick
        // webhook is a request too, so "a person did this" means a signed-in caller, not a request in flight.
        else if (!_currentUser.IsAuthenticated)
            _marks.Mark(
                BotActionNames.MarkId(
                    AuthEnums.Platform.Kick,
                    target.ToString(CultureInfo.InvariantCulture)
                ),
                verb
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
