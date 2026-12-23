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

using NomNomzBot.Api.Hubs.Dtos;

namespace NomNomzBot.Api.Hubs;

/// <summary>
/// The viewer chat group (chat-client.md §9a): which channel events it mirrors, and the viewer-safe shape of each.
/// A viewer learns that a line was removed, never which moderator removed it.
/// </summary>
public static class ViewerChatEvents
{
    public static string Group(string broadcasterId) => $"viewer-chat:{broadcasterId}";

    public static bool IsMirrored(string method) =>
        method is "message_deleted" or "chat_cleared" or "user_messages_cleared"
        || IsPublicLine(method);

    /// <summary>
    /// The one list of event lines a viewer sees, for the live push and for the history. Follows, bans and role
    /// changes are the team's business and stay out.
    /// </summary>
    public static bool IsPublicLine(string type) =>
        type
            is "subscription"
                or "resub"
                or "gift"
                or "cheer"
                or "raid"
                or "hype_train_begin"
                or "hype_train_progress"
                or "hype_train_end"
                or "poll_begin"
                or "poll_end"
                or "prediction_begin"
                or "prediction_lock"
                or "prediction_end"
                or "ad_break_begin"
                or "shoutout_sent"
                or "shoutout_received"
                or "stream_online"
                or "stream_offline"
                or "goal_begin"
                or "goal_end"
                or "charity_start"
                or "charity_stop";

    // A viewer's words with a redemption are for the streamer; standing is a moderation fact.
    public static RewardRedeemedDto ViewerSafe(RewardRedeemedDto redemption) =>
        redemption with
        {
            UserInput = null,
            CommunityStanding = null,
        };

    public static RedemptionActivityDto ViewerSafe(RedemptionActivityDto redemption) =>
        redemption with
        {
            UserInput = null,
        };

    public static object ViewerSafe(object data) =>
        data switch
        {
            MessageDeletedDto deleted => deleted with
            {
                DeletedByUserId = string.Empty,
                DeletedByDisplayName = string.Empty,
            },
            ChatClearedDto cleared => cleared with { ClearedByUserId = string.Empty },
            // The chat line of the same resub or cheer carries the words, after moderation has seen them.
            ResubAlertDto resub => resub with { Message = null },
            CheerAlertDto cheer => cheer with { Message = string.Empty },
            ShoutoutReceivedAlertDto shoutout => shoutout with { CommunityStanding = null },
            AdBreakBeganAlertDto adBreak => adBreak with
            {
                RequesterUserId = null,
                RequesterDisplayName = null,
            },
            _ => data,
        };
}
