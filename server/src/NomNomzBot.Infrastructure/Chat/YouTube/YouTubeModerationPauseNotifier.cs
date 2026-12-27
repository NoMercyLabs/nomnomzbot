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
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation;

namespace NomNomzBot.Infrastructure.Chat.YouTube;

/// <summary>
/// Makes a YouTube moderation write refused by the daily limit visible: the reason goes back to the caller and
/// the streamer gets an inbox notice. Any other refusal is left to the caller's own log.
/// </summary>
public interface IYouTubeModerationPauseNotifier
{
    Task ReportAsync(
        Guid primaryBroadcasterId,
        Result refused,
        CancellationToken cancellationToken = default
    );
}

/// <inheritdoc cref="IYouTubeModerationPauseNotifier"/>
public sealed class YouTubeModerationPauseNotifier(
    IEventBus eventBus,
    ModerationRefusalNote refusalNote,
    TimeProvider clock
) : IYouTubeModerationPauseNotifier
{
    public async Task ReportAsync(
        Guid primaryBroadcasterId,
        Result refused,
        CancellationToken cancellationToken = default
    )
    {
        if (refused.ErrorCode != "QUOTA_EXCEEDED")
            return;

        refusalNote.Set(refused.ErrorMessage);
        await eventBus.PublishAsync(
            new YouTubeModerationPausedEvent
            {
                BroadcasterId = primaryBroadcasterId,
                OccurredAt = clock.GetUtcNow(),
            },
            cancellationToken
        );
    }
}
