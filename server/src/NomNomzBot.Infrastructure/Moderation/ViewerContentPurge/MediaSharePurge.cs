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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.MediaShare.Dtos;
using NomNomzBot.Application.MediaShare.Services;
using NomNomzBot.Domain.MediaShare.Entities;
using NomNomzBot.Domain.MediaShare.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;

/// <summary>
/// Clears the viewer's media share requests that have not finished: waiting and approved ones are rejected,
/// the one that plays is skipped. The media share service refunds the entry cost in both cases. A rejection
/// publishes the same playback event a skip does, so the dashboard queue updates at once.
/// </summary>
public sealed class MediaSharePurge(
    IApplicationDbContext db,
    IMediaShareService media,
    IMediaSharePlaybackService playback,
    IEventBus bus,
    TimeProvider clock,
    ICurrentTenantService tenant
) : IViewerContentPurge
{
    private static readonly string[] Unfinished =
    [
        MediaShareStatus.Pending,
        MediaShareStatus.Approved,
        MediaShareStatus.Playing,
    ];

    public string Place => "media-share-queue";

    public bool AppliesToTimeout => true;

    /// <summary>
    /// The media share service reads the row again before it rejects or skips it, so the tenant of a request for
    /// the linked channel would hide the main channel's queue there too.
    /// </summary>
    public Task<int> PurgeAsync(PurgedViewer viewer, CancellationToken ct = default) =>
        LinkedChannelRun.RunAsync(
            tenant,
            db,
            viewer.BroadcasterId,
            () => ClearQueueAsync(viewer, ct),
            ct
        );

    private async Task<int> ClearQueueAsync(PurgedViewer viewer, CancellationToken ct)
    {
        // A request names our own user, not the platform id (its platform column holds a hash).
        List<Guid> userIds = await db
            .UserIdentities.Where(i =>
                i.Provider == viewer.Provider && i.ProviderUserId == viewer.UserId
            )
            .Select(i => i.UserId)
            .ToListAsync(ct);

        // A request from Kick or YouTube chat waits in the main channel's queue; an older one can still be here.
        Guid mainChannelId = await ConfigOwner.ResolveAsync(db, viewer.BroadcasterId, ct);
        List<MediaShareRequest> rows = await db
            .MediaShareRequests.Where(r =>
                (r.BroadcasterId == viewer.BroadcasterId || r.BroadcasterId == mainChannelId)
                && userIds.Contains(r.RequesterUserId)
                && Unfinished.Contains(r.Status)
            )
            .AsNoTracking()
            .ToListAsync(ct);

        int removed = 0;
        // The playing item goes last: by then none of this viewer's items can be loaded after it.
        foreach (MediaShareRequest row in rows.OrderBy(r => r.Status == MediaShareStatus.Playing))
        {
            bool done = row.Status switch
            {
                MediaShareStatus.Playing => (
                    await playback.SkipItemAsync(row.BroadcasterId, row.Id, ct)
                ).IsSuccess,
                _ => await RejectAsync(row.BroadcasterId, row.Id, ct),
            };
            if (done)
                removed++;
        }
        return removed;
    }

    private async Task<bool> RejectAsync(Guid broadcasterId, Guid requestId, CancellationToken ct)
    {
        Result<MediaShareRequestDto> rejected = await media.RejectAsync(
            broadcasterId,
            requestId,
            SystemModerator.Id,
            ct
        );
        if (!rejected.IsSuccess)
            return false;

        await bus.PublishAsync(
            new MediaSharePlaybackChangedEvent
            {
                BroadcasterId = broadcasterId,
                RequestId = requestId,
                Status = MediaShareStatus.Rejected,
                OccurredAt = clock.GetUtcNow().UtcDateTime,
            },
            ct
        );
        return true;
    }
}
