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
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>
/// Pushes news about something the streamer has once (settings, OBS, VTube Studio) to the dashboards of every
/// channel that runs it. Each push carries the id of its own channel, because a dashboard hears only the
/// channel that is selected. An event without a channel reaches nobody.
/// </summary>
internal static class StreamerDashboards
{
    public static async Task PushAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        Func<string, Task> push,
        CancellationToken ct
    )
    {
        if (broadcasterId == Guid.Empty)
            return;

        foreach (Guid channel in await ConfigOwner.ChannelsRunningAsync(db, broadcasterId, ct))
            await push(channel.ToString());
    }
}
