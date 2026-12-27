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

using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Widgets.Entities;

namespace NomNomzBot.Infrastructure.Widgets;

/// <summary>
/// Gives recent_followers its list back on join: the newest <c>count</c> follow alerts from the alert captures,
/// oldest first, because the widget puts each follow it receives on top.
/// </summary>
internal sealed class RecentFollowersSeedProvider(IApplicationDbContext db) : IWidgetSeedProvider
{
    private const string FollowEvent = "follow";
    private const int DefaultCount = 5; // recent_followers.vue starts with count 5

    public string NaturalKey => "recent_followers";

    public async Task<IReadOnlyList<WidgetSeedFrame>> SeedAsync(
        Guid broadcasterId,
        Widget widget,
        CancellationToken cancellationToken
    )
    {
        LockdownHeldTimes held = await LockdownHeldTimes.LoadAsync(
            db,
            broadcasterId,
            cancellationToken
        );
        // All of them, not just the count: a name from a lockdown must not cost an older follower a place.
        List<RenderedAlertCapture> captures = await db
            .RenderedAlertCaptures.AsNoTracking()
            .Where(c => c.BroadcasterId == broadcasterId && c.EventType == FollowEvent)
            .OrderByDescending(c => c.CreatedAt)
            .ThenByDescending(c => c.Id)
            .ToListAsync(cancellationToken);

        List<RenderedAlertCapture> newest =
        [
            .. captures.Where(c => !held.Covers(c.CreatedAt)).Take(Count(widget)),
        ];
        newest.Reverse();
        return
        [
            .. newest.Select(c => new WidgetSeedFrame(
                FollowEvent,
                JsonSerializer.Deserialize<JsonElement>(c.Payload),
                new DateTimeOffset(DateTime.SpecifyKind(c.CreatedAt, DateTimeKind.Utc))
            )),
        ];
    }

    private static int Count(Widget widget) =>
        int.TryParse(
            WidgetSettingText.Read(widget, "count"),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out int count
        )
        && count > 0
            ? count
            : DefaultCount;
}
