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

using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Infrastructure.Platform.Eventing;

namespace NomNomzBot.Infrastructure.Tests.Platform.Eventing;

/// <summary>The registry as Twitch leaves it after the bot was banned: every chat-read topic revoked.</summary>
internal static class RevokedBotSeed
{
    public const string BannedReason = "chat_user_banned";

    public static async Task BanAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        string botTwitchUserId,
        DateTime bannedAt
    )
    {
        EventSubConditionBuilder conditions = new();
        foreach (string eventType in EventSubConditionBuilder.ChatReadEvents)
            db.EventSubSubscriptions.Add(
                new()
                {
                    BroadcasterId = broadcasterId,
                    Provider = "twitch",
                    EventType = eventType,
                    Version = conditions.GetVersion(eventType),
                    Condition = new() { ["user_id"] = botTwitchUserId },
                    Transport = "websocket",
                    Status = "revoked",
                    Enabled = false,
                    TwitchSubscriptionId = $"sub-{broadcasterId:N}-{eventType}",
                    LastError = BannedReason,
                    CreatedAt = bannedAt,
                    UpdatedAt = bannedAt,
                }
            );
        await db.SaveChangesAsync();
    }
}
