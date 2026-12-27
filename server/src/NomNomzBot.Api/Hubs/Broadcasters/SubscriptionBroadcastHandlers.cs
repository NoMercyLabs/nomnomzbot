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

using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Alerts.Services;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Rewards.Events;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>Broadcasts new subscription alerts to the dashboard AND, identically, to overlay widgets + the feed.</summary>
public sealed class NewSubscriptionBroadcastHandler : IEventHandler<NewSubscriptionEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IApplicationDbContext _db;
    private readonly IWidgetNotifier _widgets;
    private readonly IAlertQueueService _alertQueue;
    private readonly IWidgetService _widgetService;

    public NewSubscriptionBroadcastHandler(
        IDashboardNotifier notifier,
        IApplicationDbContext db,
        IWidgetNotifier widgets,
        IAlertQueueService alertQueue,
        IWidgetService widgetService
    )
    {
        _notifier = notifier;
        _db = db;
        _widgets = widgets;
        _alertQueue = alertQueue;
        _widgetService = widgetService;
    }

    public async Task HandleAsync(NewSubscriptionEvent @event, CancellationToken ct = default)
    {
        // A gifted recipient did not subscribe themselves; the gifter's batch alert already covers them.
        if (@event.BroadcasterId == Guid.Empty || @event.IsGift)
            return;

        SubscriptionAlertDto dto = new(
            @event.UserId,
            @event.UserDisplayName,
            @event.Tier,
            @event.Provider
        );

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "subscription",
            dto,
            ct,
            userId: @event.UserId,
            userDisplayName: @event.UserDisplayName,
            source: @event
        );

        await OverlayAlertBroadcast.ToOverlaysAsync(
            _db,
            _widgets,
            _alertQueue,
            _widgetService,
            @event.BroadcasterId,
            @event.Provider,
            "subscription",
            dto,
            @event.EventId.ToString(),
            ct
        );
    }
}

/// <summary>Broadcasts resubscription alerts to the dashboard AND, identically, to overlay widgets + the feed.</summary>
public sealed class ResubscriptionBroadcastHandler : IEventHandler<ResubscriptionEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IApplicationDbContext _db;
    private readonly IWidgetNotifier _widgets;
    private readonly IAlertQueueService _alertQueue;
    private readonly IWidgetService _widgetService;
    private readonly IHeldTextService? _heldText;

    public ResubscriptionBroadcastHandler(
        IDashboardNotifier notifier,
        IApplicationDbContext db,
        IWidgetNotifier widgets,
        IAlertQueueService alertQueue,
        IWidgetService widgetService,
        IHeldTextService? heldText = null
    )
    {
        _notifier = notifier;
        _db = db;
        _widgets = widgets;
        _alertQueue = alertQueue;
        _widgetService = widgetService;
        _heldText = heldText;
    }

    public async Task HandleAsync(ResubscriptionEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        bool messageHeld =
            _heldText is not null
            && !string.IsNullOrWhiteSpace(@event.Message)
            && await _heldText.IsTextHeldAsync(
                @event.BroadcasterId,
                @event.UserId,
                @event.Message,
                ct,
                @event.OccurredAt,
                @event.Provider
            );

        ResubAlertDto dto = new(
            @event.UserId,
            @event.UserDisplayName,
            @event.Tier,
            @event.CumulativeMonths,
            @event.StreakMonths ?? 0,
            messageHeld ? null : @event.Message,
            @event.Provider
        );

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "resub",
            dto,
            ct,
            userId: @event.UserId,
            userDisplayName: @event.UserDisplayName,
            source: @event
        );

        await OverlayAlertBroadcast.ToOverlaysAsync(
            _db,
            _widgets,
            _alertQueue,
            _widgetService,
            @event.BroadcasterId,
            @event.Provider,
            "resub",
            dto,
            @event.EventId.ToString(),
            ct
        );
    }
}

/// <summary>Broadcasts gift subscription alerts to the dashboard AND, identically, to overlay widgets + the feed.</summary>
public sealed class GiftSubscriptionBroadcastHandler : IEventHandler<GiftSubscriptionEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IApplicationDbContext _db;
    private readonly IWidgetNotifier _widgets;
    private readonly IAlertQueueService _alertQueue;
    private readonly IWidgetService _widgetService;

    public GiftSubscriptionBroadcastHandler(
        IDashboardNotifier notifier,
        IApplicationDbContext db,
        IWidgetNotifier widgets,
        IAlertQueueService alertQueue,
        IWidgetService widgetService
    )
    {
        _notifier = notifier;
        _db = db;
        _widgets = widgets;
        _alertQueue = alertQueue;
        _widgetService = widgetService;
    }

    public async Task HandleAsync(GiftSubscriptionEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        GiftSubAlertDto dto = new(
            @event.IsAnonymous ? null : @event.GifterUserId,
            @event.IsAnonymous ? "Anonymous" : @event.GifterDisplayName,
            @event.Tier,
            @event.GiftCount,
            @event.IsAnonymous,
            @event.Provider
        );

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "gift",
            dto,
            ct,
            userId: @event.IsAnonymous ? null : @event.GifterUserId,
            userDisplayName: @event.IsAnonymous ? "Anonymous" : @event.GifterDisplayName,
            source: @event
        );

        await OverlayAlertBroadcast.ToOverlaysAsync(
            _db,
            _widgets,
            _alertQueue,
            _widgetService,
            @event.BroadcasterId,
            @event.Provider,
            "gift",
            dto,
            @event.EventId.ToString(),
            ct
        );
    }
}
