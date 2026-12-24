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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;

namespace NomNomzBot.Infrastructure.Platform.Eventing;

/// <summary>
/// Moves the chat subscriptions of one channel to the account that may read there after the voice of the
/// channel changed: the shared bot where it was picked, the streamer's own sign-in everywhere else.
/// </summary>
public sealed class ChannelChatReader(
    ITwitchEventSubService eventSub,
    ILogger<ChannelChatReader> logger
)
{
    /// <summary>A refused move is logged, never thrown: the five-minute sync tries again.</summary>
    public async Task FollowVoiceAsync(Guid broadcasterId, CancellationToken cancellationToken)
    {
        try
        {
            Result moved = await eventSub.EnsureSubscribedAsync(
                broadcasterId,
                [.. EventSubConditionBuilder.ChatReadEvents],
                cancellationToken
            );
            if (moved.IsFailure)
                logger.LogWarning(
                    "The chat reader of {BroadcasterId} did not move: {Error} ({Code})",
                    broadcasterId,
                    moved.ErrorMessage,
                    moved.ErrorCode
                );
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "The chat reader of {BroadcasterId} did not move", broadcasterId);
        }
    }
}
