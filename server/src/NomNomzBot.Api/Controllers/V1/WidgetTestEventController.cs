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

using System.Text.Json;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Identifiers;
using NomNomzBot.Api.Middleware;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Dashboard.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Widgets.Entities;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>Fire a sample overlay event so a streamer (or we) can PREVIEW a widget without waiting for a real
/// follow/sub/cheer — the "test this overlay" affordance. It routes a representative <c>WidgetEvent</c> through the
/// exact same dispatch a real event uses (<see cref="WidgetAlertDispatch"/>), so only the widgets that subscribe to
/// that event type react, exactly as they would live.</summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/widgets")]
[Authorize]
[Tags("Widgets")]
[StreamerSettings]
public sealed class WidgetTestEventController : BaseController
{
    private readonly IApplicationDbContext _db;
    private readonly IWidgetNotifier _notifier;
    private readonly IOverlayPresenceRegistry _presence;
    private readonly TimeProvider _clock;

    public WidgetTestEventController(
        IApplicationDbContext db,
        IWidgetNotifier notifier,
        IOverlayPresenceRegistry presence,
        TimeProvider clock
    )
    {
        _db = db;
        _notifier = notifier;
        _presence = presence;
        _clock = clock;
    }

    /// <summary>The sample payload of every event type, keyed by type, plus the fallback under "_default". The
    /// editor preview fires from this table, so a preview test sends what <see cref="Fire"/> sends. With a
    /// <paramref name="widgetId"/> the table carries that widget's own samples, as <see cref="Fire"/> does.</summary>
    [RequireAction("widget:read")]
    [HttpGet("test-event/samples")]
    [ProducesResponseType<StatusResponseDto<Dictionary<string, object>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Samples(
        string channelId,
        [FromQuery] string? widgetId,
        CancellationToken ct
    )
    {
        bool hasChannel = TryDecode(channelId, out Guid broadcasterId);
        string? widgetKey = hasChannel ? await GalleryKeyAsync(broadcasterId, widgetId, ct) : null;
        Dictionary<string, object> table = WidgetTestSamples.Table(_clock.GetUtcNow(), widgetKey);
        if (hasChannel)
            await UseOwnChannelAsync(table[RaidRecapEvent], broadcasterId, ct);
        return Ok(new StatusResponseDto<Dictionary<string, object>> { Data = table });
    }

    /// <summary>Fire a sample event of <paramref name="request"/>.EventType at the one widget <paramref name="widgetId"/>.</summary>
    [RequireAction("widget:write")]
    [HttpPost("{widgetId}/test-event")]
    [ProducesResponseType<StatusResponseDto<WidgetTestEventResult>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Fire(
        string channelId,
        string widgetId,
        [FromBody] WidgetTestEventRequest request,
        CancellationToken ct
    )
    {
        // No null guard: [ApiController] on BaseController rejects a null or unbindable body with a 400 before
        // this runs, so the check was unreachable and only made the annotation look like it could lie.
        if (string.IsNullOrWhiteSpace(request.EventType))
            return BadRequestResponse("An eventType is required.");

        if (!TryDecode(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        if (!TryDecode(widgetId, out Guid targetId))
            return BadRequestResponse("Invalid widget id.");

        Widget? widget = await _db
            .Widgets.AsNoTracking()
            .FirstOrDefaultAsync(w => w.Id == targetId && w.BroadcasterId == broadcasterId, ct);
        if (widget is null)
            return NotFoundResponse("Widget not found.");

        // A custom payload arrives as JsonElement values (parsed from the body); normalize them to plain CLR so
        // the WidgetEvent serializes as real values, not {"ValueKind":...} — otherwise a widget driven by the
        // payload (chat box / poll / emote wall reading message + fragments) receives garbage and renders nothing.
        object data = request.Data switch
        {
            { } custom => WidgetTestSamples.MarkAsTest(
                custom.ToDictionary(pair => pair.Key, pair => Normalize(pair.Value))
            ),
            _ => WidgetTestSamples.For(
                request.EventType,
                _clock.GetUtcNow(),
                await GalleryKeyAsync(widget, ct)
            ),
        };
        await UseOwnChannelAsync(data, broadcasterId, ct);

        // The same push a real event makes, but to this one widget's hub group only: a test on one overlay's
        // page must never play on the channel's other overlays. Only a widget that is on and subscribes the
        // event is sent it, as it would be live; the answer says which of the three outcomes happened.
        List<Widget> listening = WidgetAlertRouting
            .Subscribers([widget], request.EventType)
            .ToList();
        int pushed = await WidgetAlertDispatch.PushAsync(
            _notifier,
            broadcasterId,
            listening,
            request.EventType,
            data,
            ct
        );

        return Ok(
            new StatusResponseDto<WidgetTestEventResult>
            {
                Data = new WidgetTestEventResult(
                    pushed > 0,
                    pushed > 0 && _presence.IsWidgetAttached(broadcasterId, widget.Id)
                ),
            }
        );
    }

    private const string RaidRecapEvent = "raid_recap.show";

    private async Task<string?> GalleryKeyAsync(Widget widget, CancellationToken ct) =>
        widget.GalleryItemId switch
        {
            null => null,
            { } galleryId => await _db
                .WidgetGalleryItems.AsNoTracking()
                .Where(g => g.Id == galleryId)
                .Select(g => g.NaturalKey)
                .FirstOrDefaultAsync(ct),
        };

    private async Task<string?> GalleryKeyAsync(
        Guid broadcasterId,
        string? widgetId,
        CancellationToken ct
    )
    {
        if (widgetId is null || !TryDecode(widgetId, out Guid targetId))
            return null;

        Widget? widget = await _db
            .Widgets.AsNoTracking()
            .FirstOrDefaultAsync(w => w.Id == targetId && w.BroadcasterId == broadcasterId, ct);
        return widget is null ? null : await GalleryKeyAsync(widget, ct);
    }

    private static bool TryDecode(string id, out Guid value) =>
        GuidUlidCodec.TryDecode(id, out value) || Guid.TryParse(id, out value);

    /// <summary>A recap sample shows the channel's own name and profile picture, as a real raid does: the widget's
    /// avatar watermark has nothing to draw from a made-up channel. The numbers stay sample numbers.</summary>
    private async Task UseOwnChannelAsync(object sample, Guid broadcasterId, CancellationToken ct)
    {
        if (sample is not StreamStatsDto recap)
            return;
        StreamStatsChannelDto? own = await _db
            .Channels.AsNoTracking()
            .Where(c => c.Id == broadcasterId)
            .Join(
                _db.Users.AsNoTracking(),
                c => c.OwnerUserId,
                u => u.Id,
                (c, u) =>
                    new StreamStatsChannelDto
                    {
                        Name = u.DisplayName,
                        AvatarUrl = u.ProfileImageUrl,
                    }
            )
            .FirstOrDefaultAsync(ct);
        if (own is not null)
            recap.Channel = own;
    }

    /// <summary>Coerce a value (a <see cref="JsonElement"/> when it came from the request body) to a plain CLR
    /// object graph so it round-trips through the hub serializer as its value, not its reflected properties.</summary>
    private static object? Normalize(object? value)
    {
        if (value is not JsonElement element)
            return value;

        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.TryGetInt64(out long l) ? l : element.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null,
            JsonValueKind.Array => element
                .EnumerateArray()
                .Select(item => Normalize(item))
                .ToList(),
            JsonValueKind.Object => element
                .EnumerateObject()
                .ToDictionary(property => property.Name, property => Normalize(property.Value)),
            _ => null,
        };
    }
}

/// <summary>The test-fire request: an event type, and an optional explicit payload (a sample is used when omitted).</summary>
public sealed record WidgetTestEventRequest(string EventType, Dictionary<string, object?>? Data);

/// <summary>What a test fire did for the one overlay it targeted: whether the overlay reacts to the event (so it
/// was sent), and whether a browser source had it open to play it.</summary>
public sealed record WidgetTestEventResult(bool Delivered, bool Attached);
