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

using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Application.Chat.Services;

/// <summary>
/// Sends a chat message AS THE LOGGED-IN OPERATOR (chat-client.md §3.3) — the dashboard composer's send verb,
/// distinct from the bot's <c>IChatProvider.SendMessageAsync</c> (which stays for automation/announcements).
/// It posts <c>/helix/chat/messages</c> on the <em>operator's own</em> Twitch token with the operator's Twitch
/// user id as <c>sender_id</c>, so a moderator typing in a channel they moderate appears as themselves, not the
/// bot. The target channel and the operator identity travel in; Twitch is the authority on whether the operator
/// may speak there (a ban/timeout surfaces as a typed failure, never a silent success).
/// </summary>
public interface IOperatorChatSender
{
    /// <summary>
    /// Sends <paramref name="message"/> to <paramref name="broadcasterId"/> as <paramref name="operatorUserId"/>.
    /// Optional <paramref name="replyToMessageId"/> makes it a reply. Returns a failure (never throws) when the
    /// operator has no linked Twitch identity, the channel is unknown, or Twitch rejects the send. The value is
    /// Twitch's id of the sent message; a message Twitch dropped fails with the drop code (e.g. automod_held).
    /// </summary>
    Task<Result<string>> SendAsUserAsync(
        Guid operatorUserId,
        Guid broadcasterId,
        string message,
        string? replyToMessageId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Same send, for any Twitch channel by its Twitch id (a channel off the bot has no tenant). Needs the
    /// operator's <c>user:write:chat</c> scope: without it the result fails <c>missing_scope</c> naming the scope,
    /// and Twitch is never called.
    /// </summary>
    Task<Result<string>> SendToTwitchChannelAsync(
        Guid operatorUserId,
        string twitchChannelId,
        string message,
        string? replyToMessageId,
        CancellationToken ct = default
    );
}
