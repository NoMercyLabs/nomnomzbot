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
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Widgets;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>
/// <see cref="IRenderedAlertReplayer"/> over the <see cref="RenderedAlertCapture"/> rows
/// <see cref="WidgetAlertDispatch"/> wrote at the original push: each captured payload goes out, in capture order,
/// through the same <see cref="WidgetAlertDispatch.PushAsync"/> a live alert uses, to the widgets subscribed to it
/// now. It names nobody who opted out since (<see cref="RenderedAlertPrivacy"/>). It writes nothing — a replay is
/// not a new alert, so it is never captured again.
/// </summary>
public sealed class RenderedAlertReplayer(IApplicationDbContext db, IWidgetNotifier notifier)
    : IRenderedAlertReplayer
{
    public async Task<int> ResendAsync(
        Guid broadcasterId,
        string channelEventId,
        bool includeTts,
        CancellationToken ct = default
    )
    {
        // A linked chat's alert is captured on the overlays' channel, past the request's own tenant. One from
        // before the overlays were shared is still on the chat's own channel.
        Guid overlayChannelId = await ConfigOwner.ResolveAsync(db, broadcasterId, ct);
        List<RenderedAlertCapture> captures = await db
            .RenderedAlertCaptures.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(c =>
                (c.BroadcasterId == overlayChannelId || c.BroadcasterId == broadcasterId)
                && c.ChannelEventId == channelEventId
                && (includeTts || c.EventType != TtsSpeakBroadcastHandler.WidgetEventType)
            )
            .OrderBy(c => c.Id)
            .ToListAsync(ct);
        if (captures.Count == 0)
            return 0;

        List<Widget> widgets = await db
            .Widgets.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(widget => widget.BroadcasterId == overlayChannelId && widget.DeletedAt == null)
            .ToListAsync(ct);

        HiddenPeople hidden = await db.HiddenFromOverlaysAsync(broadcasterId, ct);
        int pushed = 0;
        foreach (RenderedAlertCapture capture in captures)
        {
            if (RenderedAlertPrivacy.Shown(capture.Payload, hidden) is not { } payload)
                continue;
            pushed += await WidgetAlertDispatch.PushAsync(
                notifier,
                overlayChannelId,
                WidgetAlertRouting.Subscribers(widgets, capture.EventType),
                capture.EventType,
                payload,
                ct
            );
        }

        return pushed;
    }
}
