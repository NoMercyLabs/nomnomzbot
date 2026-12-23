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
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Chat.YouTube;

/// <summary>
/// Tells the streamer, once per offline period, that a bot message to YouTube was not sent because there is
/// no live chat. The message is not queued: YouTube has no chat while offline, and a timer line or a reply
/// posted on the next stream would arrive out of place.
/// </summary>
public interface IYouTubeOfflineSendNotifier
{
    Task NotifyDroppedAsync(Guid tenantId, CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="IYouTubeOfflineSendNotifier"/>
public sealed class YouTubeOfflineSendNotifier(
    IApplicationDbContext db,
    IYouTubeLiveChatSessionRegistry sessions,
    IEventBus eventBus,
    TimeProvider clock
) : IYouTubeOfflineSendNotifier
{
    public async Task NotifyDroppedAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default
    )
    {
        if (!sessions.TryClaimOfflineSendNotice(tenantId))
            return;

        // The YouTube tenant is its own channel; the streamer's inbox is on the channel that holds the
        // YouTube connection, owned by the same user.
        Guid? ownerUserId = await db
            .Channels.IgnoreQueryFilters()
            .Where(c => c.Id == tenantId)
            .Select(c => (Guid?)c.OwnerUserId)
            .FirstOrDefaultAsync(cancellationToken);
        if (ownerUserId is null)
            return;

        Guid? primaryId = await db
            .Channels.IgnoreQueryFilters()
            .Where(owned =>
                db.IntegrationConnections.IgnoreQueryFilters()
                    .Any(c =>
                        c.BroadcasterId == owned.Id
                        && c.Provider == AuthEnums.IntegrationProvider.YouTube
                        && c.Status == AuthEnums.IntegrationStatus.Connected
                    )
            )
            .OwnedBy(ownerUserId.Value)
            .Select(owned => (Guid?)owned.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (primaryId is null)
            return;

        await eventBus.PublishAsync(
            new YouTubeChatSendOfflineEvent
            {
                BroadcasterId = primaryId.Value,
                YouTubeChannelId = tenantId,
                OccurredAt = clock.GetUtcNow(),
            },
            cancellationToken
        );
    }
}
