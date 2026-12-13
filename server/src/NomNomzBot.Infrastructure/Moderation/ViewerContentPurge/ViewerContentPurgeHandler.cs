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
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;

/// <summary>
/// A ban takes what the banned viewer put on the stream off it: queued songs, TTS lines waiting for approval,
/// media share requests, redemptions waiting in the queue, and the viewer's dashboard access. A timeout does
/// the same for the content places only when the channel turned it on. One purge failing never stops the rest.
/// </summary>
public sealed class ViewerContentPurgeHandler(
    IEnumerable<IViewerContentPurge> purges,
    ViewerContentPurgeSettings settings,
    ILogger<ViewerContentPurgeHandler> logger
) : IEventHandler<UserBannedEvent>, IEventHandler<UserTimedOutEvent>
{
    public Task HandleAsync(UserBannedEvent @event, CancellationToken ct = default) =>
        RunAsync(
            new(
                @event.BroadcasterId,
                @event.Provider,
                @event.TargetUserId,
                @event.TargetDisplayName,
                @event.TargetLogin,
                @event.ModeratorUserId
            ),
            purges,
            ct
        );

    public async Task HandleAsync(UserTimedOutEvent @event, CancellationToken ct = default)
    {
        if (!await settings.PurgeOnTimeoutAsync(@event.BroadcasterId, ct))
            return;

        await RunAsync(
            new(
                @event.BroadcasterId,
                @event.Provider,
                @event.TargetUserId,
                @event.TargetDisplayName,
                @event.TargetLogin,
                @event.ModeratorUserId
            ),
            purges.Where(p => p.AppliesToTimeout),
            ct
        );
    }

    private async Task RunAsync(
        PurgedViewer viewer,
        IEnumerable<IViewerContentPurge> selected,
        CancellationToken ct
    )
    {
        if (viewer.BroadcasterId == Guid.Empty)
            return;

        foreach (IViewerContentPurge purge in selected)
        {
            try
            {
                int removed = await purge.PurgeAsync(viewer, ct);
                if (removed > 0)
                    logger.LogInformation(
                        "Removed {Count} item(s) of {Viewer} from {Place} in {BroadcasterId}.",
                        removed,
                        viewer.UserId,
                        purge.Place,
                        viewer.BroadcasterId
                    );
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(
                    ex,
                    "Removing {Viewer}'s content from {Place} in {BroadcasterId} failed.",
                    viewer.UserId,
                    purge.Place,
                    viewer.BroadcasterId
                );
            }
        }
    }
}
