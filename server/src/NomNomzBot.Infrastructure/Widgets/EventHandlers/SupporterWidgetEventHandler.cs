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
using NomNomzBot.Application.Alerts.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Supporters.Events;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Widgets.EventHandlers;

/// <summary>
/// The real wire shape a <c>supporter.tip</c>/<c>supporter.membership</c>/<c>supporter.merch</c>/
/// <c>supporter.charity</c> widget event carries — every field <see cref="SupporterEventReceived"/>
/// actually publishes, reduced to what an overlay needs (no internal ids). Amounts stay in minor units
/// (cents) so the widget, not this payload, decides how to format them.
/// </summary>
public sealed record SupporterAlertPayload(
    string Kind,
    string SupporterDisplayName,
    long? AmountMinor,
    string? Currency,
    string? Tier,
    int? Quantity,
    string? MessageText,
    bool IsRecurring
)
{
    /// <summary>
    /// The name of the supporter. Follows and raids use the same field name.
    /// </summary>
    public string User => SupporterDisplayName;

    /// <summary>The amount in whole money, for example 5.50. Null when there is no amount.</summary>
    public decimal? Amount => AmountMinor is null ? null : AmountMinor.Value / 100m;
}

/// <summary>
/// Routes <see cref="SupporterEventReceived"/> (supporter-events.md P.16 — a normalized tip/membership/merch/
/// charity event from any provider) to every enabled widget subscribed to its <c>supporter.&lt;kind&gt;</c>
/// event type (<c>alerts.vue</c>/<c>event_ticker.vue</c> already declare these four
/// event types in their settings schema, but nothing ever routed a real event to them — they rendered the
/// event's true fields under a guessed shape, or never rendered anything at all). Mirrors
/// <see cref="GoalWidgetEventHandler"/>'s routing predicate (enabled + <see cref="Widget.EventSubscriptions"/>
/// contains the event type), reproduced here for the same reason: the API hub-broadcaster layer's
/// <c>WidgetAlertRouting</c> is out of reach from Infrastructure.
/// </summary>
public sealed class SupporterWidgetEventHandler : IEventHandler<SupporterEventReceived>
{
    // Not a gallery item any more (widgets-overlays.md §1.2 header) — the alert surface's stable natural key,
    // matching FirstPartyWidgetCatalogue's "alerts" entry and AlertQueueService's own constant.
    private const string AlertsSurfaceNaturalKey = "alerts";

    private readonly IApplicationDbContext _db;
    private readonly IWidgetEventNotifier _overlay;
    private readonly IAlertQueueService _alertQueue;
    private readonly IWidgetService _widgets;

    public SupporterWidgetEventHandler(
        IApplicationDbContext db,
        IWidgetEventNotifier overlay,
        IAlertQueueService alertQueue,
        IWidgetService widgets
    )
    {
        _db = db;
        _overlay = overlay;
        _alertQueue = alertQueue;
        _widgets = widgets;
    }

    public async Task HandleAsync(
        SupporterEventReceived @event,
        CancellationToken cancellationToken = default
    )
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        string eventType = $"supporter.{@event.Kind}";
        SupporterAlertPayload payload = new(
            @event.Kind,
            @event.SupporterDisplayName,
            @event.AmountMinor,
            @event.Currency,
            @event.Tier,
            @event.Quantity,
            @event.MessageText,
            @event.IsRecurring
        );

        // The one alert queue across every platform connection (widgets-overlays.md §1.2) — written FIRST,
        // regardless of whether any widget is installed or attached, with SourceKey as the cross-provider
        // attribution (patreon/shopify/treatstream/kofi/…). This is additive to the fan-out below: the queue
        // tracks + delivers to the auto-provisioned alert surface specifically, while the existing per-widget
        // loop keeps routing to every OTHER subscribed widget (goal_bar, event_ticker, custom widgets) exactly
        // as before — neither path may regress the other.
        await _alertQueue.EnqueueAsync(
            @event.BroadcasterId,
            @event.SourceKey,
            eventType,
            payload,
            cancellationToken
        );

        // The streamer has one set of overlays, on the config owner (D1); the queue above went there too.
        Guid overlayChannelId = await ConfigOwner.ResolveAsync(
            _db,
            @event.BroadcasterId,
            cancellationToken
        );

        // A lockdown of the overlays' own channel is held back by the notifier; one of the linked chat is not.
        if (
            overlayChannelId != @event.BroadcasterId
            && await _alertQueue.IsSilencedAsync(@event.BroadcasterId, cancellationToken)
        )
            return;

        // The alert surface's own delivery already ran inside EnqueueAsync above (presence-checked, honest
        // Delivered/Queued status) — resolving it again here (idempotent get-or-create) only to EXCLUDE its
        // widget id from the fan-out below, so the auto-provisioned alerts widget never receives the same
        // push twice over the same OverlayHub group.
        Result<WidgetDetail> alertsSurface = await _widgets.EnsureSystemWidgetAsync(
            overlayChannelId.ToString(),
            AlertsSurfaceNaturalKey,
            cancellationToken
        );
        Guid? alertsSurfaceId = alertsSurface.IsSuccess ? alertsSurface.Value.Id : null;

        // EventSubscriptions is a JSON-converted column — List<string>.Contains cannot translate to SQL, so the
        // channel/enabled filter runs server-side and the subscription check runs client-side (matches
        // GoalWidgetEventHandler's read for the identical reason).
        List<Widget> candidates = await _db
            .Widgets.AsNoTracking()
            .Where(w => w.BroadcasterId == overlayChannelId && w.IsEnabled)
            .ToListAsync(cancellationToken);

        List<Widget> subscribers = candidates.Where(w => w.Wants(eventType)).ToList();

        foreach (Widget widget in subscribers.Where(w => w.Id != alertsSurfaceId))
        {
            await _overlay.SendWidgetEventAsync(
                overlayChannelId,
                widget.Id,
                eventType,
                payload,
                cancellationToken
            );
        }

        // Recorded for the dashboard's Replay, like every other alert; the alerts surface counts as a subscriber
        // here because its own delivery ran in EnqueueAsync above.
        if (subscribers.Count > 0)
            await RenderedAlertCaptureLog.AppendAsync(
                _db,
                overlayChannelId,
                eventType,
                payload,
                null,
                cancellationToken
            );
    }
}
