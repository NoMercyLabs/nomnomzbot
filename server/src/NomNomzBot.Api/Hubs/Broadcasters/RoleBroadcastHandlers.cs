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
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>Broadcasts moderator role grants (<c>channel.moderator.add</c>) to the dashboard AND, identically, to overlays.</summary>
public sealed class ModeratorAddedBroadcastHandler : IEventHandler<ModeratorAddedEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IHubUserEnricher _enricher;
    private readonly IApplicationDbContext _db;
    private readonly IWidgetNotifier _widgets;
    private readonly IAlertQueueService _alertQueue;
    private readonly IWidgetService _widgetService;

    public ModeratorAddedBroadcastHandler(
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

    public async Task HandleAsync(ModeratorAddedEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        await ChannelEventLog.StoreAsync(
            _db,
            @event,
            "channel.moderator.add",
            new { @event.UserId, @event.UserDisplayName },
            ct
        );

        HubUserEnrichment? enrichment = await _enricher.EnrichAsync(
            @event.BroadcasterId,
            AuthEnums.Platform.Twitch,
            @event.UserId,
            ct
        );

        RoleChangedAlertDto dto = new(
            @event.UserId,
            @event.UserDisplayName,
            @event.UserLogin,
            enrichment?.AvatarUrl,
            enrichment?.Pronouns,
            enrichment?.CommunityStanding
        );

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "moderator_added",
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
            AuthEnums.Platform.Twitch,
            "moderator_added",
            dto,
            @event.EventId.ToString(),
            ct
        );
    }
}

/// <summary>Broadcasts moderator role revocations (<c>channel.moderator.remove</c>) to the dashboard AND overlays.</summary>
public sealed class ModeratorRemovedBroadcastHandler : IEventHandler<ModeratorRemovedEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IHubUserEnricher _enricher;
    private readonly IApplicationDbContext _db;
    private readonly IWidgetNotifier _widgets;
    private readonly IAlertQueueService _alertQueue;
    private readonly IWidgetService _widgetService;

    public ModeratorRemovedBroadcastHandler(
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

    public async Task HandleAsync(ModeratorRemovedEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        await ChannelEventLog.StoreAsync(
            _db,
            @event,
            "channel.moderator.remove",
            new { @event.UserId, @event.UserDisplayName },
            ct
        );

        HubUserEnrichment? enrichment = await _enricher.EnrichAsync(
            @event.BroadcasterId,
            AuthEnums.Platform.Twitch,
            @event.UserId,
            ct
        );

        RoleChangedAlertDto dto = new(
            @event.UserId,
            @event.UserDisplayName,
            @event.UserLogin,
            enrichment?.AvatarUrl,
            enrichment?.Pronouns,
            enrichment?.CommunityStanding
        );

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "moderator_removed",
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
            AuthEnums.Platform.Twitch,
            "moderator_removed",
            dto,
            @event.EventId.ToString(),
            ct
        );
    }
}

/// <summary>Broadcasts VIP role grants (<c>channel.vip.add</c>) to the dashboard AND, identically, to overlays.</summary>
public sealed class VipAddedBroadcastHandler : IEventHandler<VipAddedEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IHubUserEnricher _enricher;
    private readonly IApplicationDbContext _db;
    private readonly IWidgetNotifier _widgets;
    private readonly IAlertQueueService _alertQueue;
    private readonly IWidgetService _widgetService;

    public VipAddedBroadcastHandler(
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

    public async Task HandleAsync(VipAddedEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        await ChannelEventLog.StoreAsync(
            _db,
            @event,
            "channel.vip.add",
            new { @event.UserId, @event.UserDisplayName },
            ct
        );

        HubUserEnrichment? enrichment = await _enricher.EnrichAsync(
            @event.BroadcasterId,
            AuthEnums.Platform.Twitch,
            @event.UserId,
            ct
        );

        RoleChangedAlertDto dto = new(
            @event.UserId,
            @event.UserDisplayName,
            @event.UserLogin,
            enrichment?.AvatarUrl,
            enrichment?.Pronouns,
            enrichment?.CommunityStanding
        );

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "vip_added",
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
            AuthEnums.Platform.Twitch,
            "vip_added",
            dto,
            @event.EventId.ToString(),
            ct
        );
    }
}

/// <summary>Broadcasts VIP role revocations (<c>channel.vip.remove</c>) to the dashboard AND, identically, to overlays.</summary>
public sealed class VipRemovedBroadcastHandler : IEventHandler<VipRemovedEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IHubUserEnricher _enricher;
    private readonly IApplicationDbContext _db;
    private readonly IWidgetNotifier _widgets;
    private readonly IAlertQueueService _alertQueue;
    private readonly IWidgetService _widgetService;

    public VipRemovedBroadcastHandler(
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

    public async Task HandleAsync(VipRemovedEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        await ChannelEventLog.StoreAsync(
            _db,
            @event,
            "channel.vip.remove",
            new { @event.UserId, @event.UserDisplayName },
            ct
        );

        HubUserEnrichment? enrichment = await _enricher.EnrichAsync(
            @event.BroadcasterId,
            AuthEnums.Platform.Twitch,
            @event.UserId,
            ct
        );

        RoleChangedAlertDto dto = new(
            @event.UserId,
            @event.UserDisplayName,
            @event.UserLogin,
            enrichment?.AvatarUrl,
            enrichment?.Pronouns,
            enrichment?.CommunityStanding
        );

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "vip_removed",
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
            AuthEnums.Platform.Twitch,
            "vip_removed",
            dto,
            @event.EventId.ToString(),
            ct
        );
    }
}
