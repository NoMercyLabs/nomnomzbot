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
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Domain.Integrations.Events;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Twitch.Events;

namespace NomNomzBot.Infrastructure.Platform.Eventing.EventHandlers;

/// <summary>
/// The reactive half of S034: before this handler existed, a Twitch-side revocation of a subscription left the
/// tenant's Twitch <see cref="IntegrationConnection"/> reading <c>connected</c> forever — the exact "needs_reauth
/// classified from a dead auth signal" gap S003 closed for Spotify, now closed here for EventSub. Only the two
/// statuses that mean the AUTHORIZATION itself is gone (<c>authorization_revoked</c>, <c>user_removed</c>) flip
/// the connection; <c>version_removed</c> is an API-version housekeeping revocation, not an auth loss, and is
/// left alone (a future reconcile simply re-subscribes on the current version). A ban of the bot is left alone
/// too: the streamer's own sign-in still works. Nothing is said in chat, because the channel just took the bot's
/// permission to speak away; the inbox tells the streamer.
/// </summary>
public sealed class EventSubRevokedEventHandler(
    IApplicationDbContext db,
    IEventBus eventBus,
    TimeProvider clock,
    ILogger<EventSubRevokedEventHandler> logger
) : IEventHandler<EventSubRevokedEvent>
{
    private static readonly HashSet<string> AuthDeadStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "authorization_revoked",
        "user_removed",
    };

    public async Task HandleAsync(
        EventSubRevokedEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        if (@event.BroadcasterId == Guid.Empty || !AuthDeadStatuses.Contains(@event.Status))
            return;

        try
        {
            IntegrationConnection? connection = await db.IntegrationConnections.FirstOrDefaultAsync(
                c => c.Provider == "twitch" && c.BroadcasterId == @event.BroadcasterId,
                cancellationToken
            );
            if (
                connection is null
                || AuthEnums.IntegrationStatus.RequiresReconnect(connection.Status)
            )
                return;

            connection.Status = AuthEnums.IntegrationStatus.NeedsReauth;
            connection.LastErrorAt = clock.GetUtcNow().UtcDateTime;
            await RetireOwnTopicsAsync(@event.BroadcasterId, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);

            logger.LogWarning(
                "EventSub revocation ({EventType}/{Status}) flipped {BroadcasterId}'s Twitch connection to needs_reauth",
                @event.EventType,
                @event.Status,
                @event.BroadcasterId
            );

            await eventBus.PublishAsync(
                new IntegrationNeedsReauthEvent
                {
                    BroadcasterId = @event.BroadcasterId,
                    ConnectionId = connection.Id,
                    Provider = connection.Provider,
                    ConsecutiveFailureCount = connection.ConsecutiveFailureCount,
                },
                cancellationToken
            );
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(
                ex,
                "Failed to handle EventSub revocation for {BroadcasterId}",
                @event.BroadcasterId
            );
        }
    }

    // Twitch dropped every topic the streamer's sign-in paid for. The chat topics run on the bot's own sign-in.
    private async Task RetireOwnTopicsAsync(Guid broadcasterId, CancellationToken cancellationToken)
    {
        List<EventSubSubscription> topics = await db
            .EventSubSubscriptions.Where(s => s.BroadcasterId == broadcasterId)
            .ToListAsync(cancellationToken);
        foreach (
            EventSubSubscription topic in topics.Where(t =>
                !EventSubConditionBuilder.IsCost0Topic(t.EventType)
            )
        )
        {
            topic.Status = "revoked";
            topic.Enabled = false;
            topic.LastError = BotChannelAccessRules.DisconnectedReason;
        }
    }
}
