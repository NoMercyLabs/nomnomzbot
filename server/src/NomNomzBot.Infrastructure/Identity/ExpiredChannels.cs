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
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Infrastructure.Platform.Eventing;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// A deleted channel past its restore window waits for the daily purge and still holds its Twitch id. This
/// frees that id, so its owner gets a fresh channel at once. The other old rows stay until the purge.
/// </summary>
internal static class ExpiredChannels
{
    public static async Task ReleaseTwitchIdAsync(
        IApplicationDbContext db,
        string twitchChannelId,
        DateTime now,
        CancellationToken ct
    )
    {
        DateTime cutoff = ChannelDeletionPolicy.DeletedBefore(now);
        Channel? expired = await db
            .Channels.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                channel =>
                    channel.TwitchChannelId == twitchChannelId && channel.DeletedAt <= cutoff,
                ct
            );
        if (expired is null)
            return;

        expired.TwitchChannelId = null;
        expired.ExternalChannelId = $"expired:{expired.Id}";
        List<PlatformConnection> connections = await db
            .PlatformConnections.IgnoreQueryFilters()
            .Where(connection =>
                connection.ChannelId == expired.Id
                && connection.Provider == AuthEnums.Platform.Twitch
            )
            .ToListAsync(ct);
        foreach (PlatformConnection connection in connections)
            connection.ExternalChannelId = expired.ExternalChannelId;

        // They name the channel only by its Twitch id, so from here on they would look like the fresh channel's.
        List<EventSubInboxMessage> waitingEvents = await db.EventSubInbox()
            .Where(message => message.TwitchBroadcasterUserId == twitchChannelId)
            .ToListAsync(ct);
        db.EventSubInbox().RemoveRange(waitingEvents);
        await db.SaveChangesAsync(ct);
    }
}
