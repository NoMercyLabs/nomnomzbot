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
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Platform;

/// <summary>Gives loaded channels the names of the streamer's main channel, as the database has them now.</summary>
internal static class MainChannelNames
{
    internal static async Task ApplyAsync(
        IApplicationDbContext db,
        IReadOnlyCollection<ChannelContext> contexts,
        CancellationToken ct
    )
    {
        if (contexts.Count == 0)
            return;

        List<Guid> mainIds =
        [
            .. contexts.Select(context => context.ConfigBroadcasterId).Distinct(),
        ];
        // A user row made from an id alone holds that id as its name until the profile is read: not a name.
        var names = await db
            .Channels.Where(channel => mainIds.Contains(channel.Id))
            .Select(channel => new
            {
                channel.Id,
                channel.Name,
                channel.TwitchChannelId,
                channel.User.DisplayName,
                HasDisplayName = !channel.User.IsAnonymized
                    && channel.User.DisplayName != ""
                    && (
                        channel.User.TwitchUserId == null
                        || channel.User.DisplayName != channel.User.TwitchUserId
                    ),
            })
            .ToDictionaryAsync(channel => channel.Id, ct);

        foreach (ChannelContext context in contexts)
        {
            if (!names.TryGetValue(context.ConfigBroadcasterId, out var main))
                continue;

            context.Main = new(main.Name, main.TwitchChannelId);
            context.DisplayName = main.HasDisplayName ? main.DisplayName : null;
        }
    }
}
