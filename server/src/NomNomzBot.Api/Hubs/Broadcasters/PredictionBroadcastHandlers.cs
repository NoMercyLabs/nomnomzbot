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
using NomNomzBot.Domain.Community.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>Maps the shared prediction-outcome shape onto its hub DTO — reused by the broadcasters below.</summary>
internal static class PredictionAlertMapper
{
    public static IReadOnlyList<PredictionOutcomeDto> MapOutcomes(
        IReadOnlyList<PredictionOutcome> outcomes
    ) =>
        [
            .. outcomes.Select(o => new PredictionOutcomeDto(
                o.Id,
                o.Title,
                o.ChannelPoints,
                o.Users,
                o.Color
            )),
        ];

    public static PredictionBeganAlertDto Began(PredictionBeganEvent @event) =>
        new(
            @event.PredictionId,
            @event.Title,
            MapOutcomes(@event.Outcomes),
            @event.WindowSeconds,
            @event.LocksAt
        );

    public static PredictionProgressAlertDto Progress(PredictionProgressEvent @event) =>
        new(@event.PredictionId, @event.Title, MapOutcomes(@event.Outcomes), @event.LocksAt);

    public static PredictionLockedAlertDto Locked(PredictionLockedEvent @event) =>
        new(@event.PredictionId, @event.Title, MapOutcomes(@event.Outcomes));

    public static PredictionEndedAlertDto Ended(PredictionEndedEvent @event) =>
        new(
            @event.PredictionId,
            @event.Title,
            @event.Status,
            MapOutcomes(@event.Outcomes),
            @event.WinningOutcomeId
        );
}

/// <summary>Broadcasts a prediction opening (<c>channel.prediction.begin</c>) to dashboard clients AND,
/// identically, to overlay widgets + the feed (the <c>poll_prediction</c> widget binds <c>prediction_begin</c>).</summary>
public sealed class PredictionBeganBroadcastHandler : IEventHandler<PredictionBeganEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IApplicationDbContext _db;
    private readonly IWidgetNotifier _widgets;
    private readonly IAlertQueueService _alertQueue;
    private readonly IWidgetService _widgetService;

    public PredictionBeganBroadcastHandler(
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

    public async Task HandleAsync(PredictionBeganEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        PredictionBeganAlertDto dto = PredictionAlertMapper.Began(@event);

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "prediction_begin",
            dto,
            ct,
            source: @event
        );

        await OverlayAlertBroadcast.ToOverlaysAsync(
            _db,
            _widgets,
            _alertQueue,
            _widgetService,
            @event.BroadcasterId,
            AuthEnums.Platform.Twitch,
            "prediction_begin",
            dto,
            @event.EventId.ToString(),
            ct
        );
    }
}

/// <summary>Broadcasts a running prediction's pools (<c>channel.prediction.progress</c>) to dashboard clients
/// AND, identically, to overlay widgets + the feed.</summary>
public sealed class PredictionProgressBroadcastHandler : IEventHandler<PredictionProgressEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IApplicationDbContext _db;
    private readonly IWidgetNotifier _widgets;
    private readonly IAlertQueueService _alertQueue;
    private readonly IWidgetService _widgetService;

    public PredictionProgressBroadcastHandler(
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

    public async Task HandleAsync(PredictionProgressEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        PredictionProgressAlertDto dto = PredictionAlertMapper.Progress(@event);

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "prediction_progress",
            dto,
            ct
        );

        await OverlayAlertBroadcast.ToOverlaysAsync(
            _db,
            _widgets,
            _alertQueue,
            _widgetService,
            @event.BroadcasterId,
            AuthEnums.Platform.Twitch,
            "prediction_progress",
            dto,
            @event.EventId.ToString(),
            ct
        );
    }
}

/// <summary>Broadcasts a prediction's vote lock (<c>channel.prediction.lock</c>) to dashboard clients AND,
/// identically, to overlay widgets + the feed.</summary>
public sealed class PredictionLockedBroadcastHandler : IEventHandler<PredictionLockedEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IApplicationDbContext _db;
    private readonly IWidgetNotifier _widgets;
    private readonly IAlertQueueService _alertQueue;
    private readonly IWidgetService _widgetService;

    public PredictionLockedBroadcastHandler(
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

    public async Task HandleAsync(PredictionLockedEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        PredictionLockedAlertDto dto = PredictionAlertMapper.Locked(@event);

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "prediction_lock",
            dto,
            ct,
            source: @event
        );

        await OverlayAlertBroadcast.ToOverlaysAsync(
            _db,
            _widgets,
            _alertQueue,
            _widgetService,
            @event.BroadcasterId,
            AuthEnums.Platform.Twitch,
            "prediction_lock",
            dto,
            @event.EventId.ToString(),
            ct
        );
    }
}

/// <summary>Broadcasts a prediction's resolution/cancellation (<c>channel.prediction.end</c>) to dashboard
/// clients AND, identically, to overlay widgets + the feed.</summary>
public sealed class PredictionEndedBroadcastHandler : IEventHandler<PredictionEndedEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IApplicationDbContext _db;
    private readonly IWidgetNotifier _widgets;
    private readonly IAlertQueueService _alertQueue;
    private readonly IWidgetService _widgetService;

    public PredictionEndedBroadcastHandler(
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

    public async Task HandleAsync(PredictionEndedEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        PredictionEndedAlertDto dto = PredictionAlertMapper.Ended(@event);

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "prediction_end",
            dto,
            ct,
            source: @event
        );

        await OverlayAlertBroadcast.ToOverlaysAsync(
            _db,
            _widgets,
            _alertQueue,
            _widgetService,
            @event.BroadcasterId,
            AuthEnums.Platform.Twitch,
            "prediction_end",
            dto,
            @event.EventId.ToString(),
            ct
        );
    }
}
