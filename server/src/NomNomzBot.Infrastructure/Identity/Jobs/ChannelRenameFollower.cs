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
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Identity.Jobs;

/// <summary>
/// Gives a channel the new login after its streamer renamed on Twitch. Several paths refresh the streamer's
/// <see cref="User"/> row; this compares that row with the channel, so every one of them is covered. The names
/// the running bot speaks follow in the same pass.
/// </summary>
internal static class ChannelRenameFollower
{
    /// <summary>Renames every Twitch channel whose saved login is not its streamer's, and returns how many.</summary>
    internal static async Task<int> FollowAsync(
        IApplicationDbContext db,
        IChannelRegistry registry,
        IEventBus eventBus,
        CancellationToken ct
    )
    {
        // A user row made from an id alone holds that id as its name until the profile is read: not a rename.
        var renamed = await db
            .Channels.Join(
                db.Users,
                channel => channel.TwitchChannelId,
                user => user.TwitchUserId,
                (channel, user) => new { Channel = channel, User = user }
            )
            .Where(row =>
                row.Channel.TwitchChannelId != null
                && !row.User.IsAnonymized
                && row.User.Username != ""
                && row.User.Username != row.User.TwitchUserId
                && row.Channel.Name != row.User.Username
            )
            .Select(row => new { row.Channel, Login = row.User.Username })
            .ToListAsync(ct);

        foreach (var row in renamed)
        {
            row.Channel.Name = row.Login;
            row.Channel.NameNormalized = row.Login.ToLowerInvariant();
        }

        if (renamed.Count > 0)
            await db.SaveChangesAsync(ct);

        // Also without a rename: a streamer can change only the capitals of the display name.
        await MainChannelNames.ApplyAsync(db, registry.GetAll(), ct);

        foreach (Channel channel in renamed.Select(row => row.Channel))
        {
            if (registry.Get(channel.Id) is { } context)
                context.ChannelName = channel.Name;

            await eventBus.PublishAsync(
                new ChannelConfigChangedEvent
                {
                    BroadcasterId = channel.Id,
                    Domain = "channels",
                    EntityId = channel.Id.ToString(),
                    Action = "renamed",
                },
                ct
            );
        }

        return renamed.Count;
    }
}
