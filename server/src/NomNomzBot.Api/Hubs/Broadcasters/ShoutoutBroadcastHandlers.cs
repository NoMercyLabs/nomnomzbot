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
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Stream.Events;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>
/// Broadcasts an outgoing shoutout (<c>channel.shoutout.create</c> — this channel shouted another broadcaster
/// out) to dashboard clients.
/// </summary>
public sealed class ShoutoutSentBroadcastHandler : IEventHandler<ShoutoutSentEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IApplicationDbContext _db;
    private readonly IWidgetNotifier _widgets;
    private readonly IAlertQueueService _alertQueue;
    private readonly IWidgetService _widgetService;

    public ShoutoutSentBroadcastHandler(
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

    public async Task HandleAsync(ShoutoutSentEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        await ChannelEventLog.StoreAsync(
            _db,
            @event,
            StoredChatEvents.ShoutoutSent,
            new { @event.ToUserId, @event.ToDisplayName },
            ct
        );

        ShoutoutSentAlertDto dto = new(@event.ToUserId, @event.ToDisplayName);

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "shoutout_sent",
            dto,
            ct,
            userId: @event.ToUserId,
            userDisplayName: @event.ToDisplayName,
            source: @event
        );

        // Mirrors ShoutoutReceivedBroadcastHandler below — an outgoing !so previously only reached the
        // dashboard toast, never the overlay, so no on-stream visual/audio alert widget could react to it.
        await OverlayAlertBroadcast.ToOverlaysAsync(
            _db,
            _widgets,
            _alertQueue,
            _widgetService,
            @event.BroadcasterId,
            AuthEnums.Platform.Twitch,
            "shoutout_sent",
            dto,
            @event.EventId.ToString(),
            ct
        );
    }
}

/// <summary>
/// Broadcasts an incoming shoutout (<c>channel.shoutout.receive</c> — another broadcaster shouted this channel
/// out) to dashboard clients.
/// </summary>
public sealed class ShoutoutReceivedBroadcastHandler : IEventHandler<ShoutoutReceivedEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IHubUserEnricher _enricher;
    private readonly IApplicationDbContext _db;
    private readonly IWidgetNotifier _widgets;
    private readonly IAlertQueueService _alertQueue;
    private readonly IWidgetService _widgetService;

    public ShoutoutReceivedBroadcastHandler(
        IDashboardNotifier notifier,
        IHubUserEnricher enricher,
        IApplicationDbContext db,
        IWidgetNotifier widgets,
        IAlertQueueService alertQueue,
        IWidgetService widgetService
    )
    {
        _notifier = notifier;
        _enricher = enricher;
        _db = db;
        _widgets = widgets;
        _alertQueue = alertQueue;
        _widgetService = widgetService;
    }

    public async Task HandleAsync(ShoutoutReceivedEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        await ChannelEventLog.StoreAsync(
            _db,
            @event,
            StoredChatEvents.ShoutoutReceived,
            new
            {
                @event.FromBroadcasterId,
                @event.FromBroadcasterDisplayName,
                @event.ViewerCount,
            },
            ct
        );

        HubUserEnrichment? enrichment = await _enricher.EnrichAsync(
            @event.BroadcasterId,
            AuthEnums.Platform.Twitch,
            @event.FromBroadcasterId,
            ct
        );

        ShoutoutReceivedAlertDto dto = new(
            @event.FromBroadcasterId,
            @event.FromBroadcasterDisplayName,
            @event.FromBroadcasterLogin,
            @event.ViewerCount,
            enrichment?.AvatarUrl,
            enrichment?.Pronouns,
            enrichment?.CommunityStanding
        );

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "shoutout_received",
            dto,
            ct,
            userId: @event.FromBroadcasterId,
            userDisplayName: @event.FromBroadcasterDisplayName,
            source: @event
        );

        await OverlayAlertBroadcast.ToOverlaysAsync(
            _db,
            _widgets,
            _alertQueue,
            _widgetService,
            @event.BroadcasterId,
            AuthEnums.Platform.Twitch,
            "shoutout_received",
            dto,
            @event.EventId.ToString(),
            ct
        );
    }
}
