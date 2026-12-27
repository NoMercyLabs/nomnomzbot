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

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Chat;

/// <summary>
/// Allows "send as the bot" only to the broadcaster of a channel with its own active Twitch or Kick bot. The
/// custom-bot query matches the one <c>HelixChatProvider</c> signs the bot send with, so the policy and the
/// sender never disagree about which bot speaks.
/// </summary>
public sealed class ChatSenderPolicy(IApplicationDbContext db) : IChatSenderPolicy
{
    private const string Refusal =
        "Only the broadcaster can send as the bot, and only with the channel's own bot account.";

    public async Task<Result> CanSendAsBotAsync(
        Guid callerId,
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        // A Kick channel has its own id, so its broadcaster is the owner on the row.
        bool ownsKickChannel = await db.Channels.AnyAsync(
            channel =>
                channel.Id == broadcasterId
                && channel.Provider == AuthEnums.Platform.Kick
                && channel.OwnerUserId == callerId,
            ct
        );
        if (ownsKickChannel && await KickConnections.OwnBotAsync(db, broadcasterId, ct) is not null)
            return Result.Success();

        if (callerId != broadcasterId)
            return Result.Failure(Refusal, "bot_sender_not_allowed");

        bool hasOwnBot = await ChannelOwnBots
            .Of(db, broadcasterId)
            .Join(
                db.IntegrationConnections.IgnoreQueryFilters(),
                b => b.ConnectionId,
                c => c.Id,
                (_, c) => c
            )
            .AnyAsync(c => c.DeletedAt == null, ct);

        return hasOwnBot ? Result.Success() : Result.Failure(Refusal, "bot_sender_not_allowed");
    }
}
