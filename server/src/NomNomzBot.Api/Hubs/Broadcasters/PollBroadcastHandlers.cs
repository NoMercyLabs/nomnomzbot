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

/// <summary>Maps the shared poll-choice shape onto its hub DTO — reused by all three poll broadcasters below.</summary>
internal static class PollAlertMapper
{
    public static IReadOnlyList<PollChoiceDto> MapChoices(IReadOnlyList<PollChoice> choices) =>
        [.. choices.Select(c => new PollChoiceDto(c.Id, c.Title, c.Votes, c.ChannelPointsVotes))];

    public static PollBeganAlertDto Began(PollBeganEvent @event) =>
        new(
            @event.PollId,
            @event.Title,
            MapChoices(@event.Choices),
            @event.DurationSeconds,
            @event.EndsAt
        );

    public static PollProgressAlertDto Progress(PollProgressEvent @event) =>
        new(@event.PollId, @event.Title, MapChoices(@event.Choices), @event.EndsAt);

    public static PollEndedAlertDto Ended(PollEndedEvent @event) =>
        new(
            @event.PollId,
            @event.Title,
            @event.Status,
            MapChoices(@event.Choices),
            @event.WinningChoiceId
        );
}

/// <summary>Broadcasts a poll opening (<c>channel.poll.begin</c>) to dashboard clients AND, identically, to
/// overlay widgets + the feed (the <c>poll_prediction</c> widget binds <c>poll_begin</c>).</summary>
public sealed class PollBeganBroadcastHandler : IEventHandler<PollBeganEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IApplicationDbContext _db;
    private readonly IWidgetNotifier _widgets;
    private readonly IAlertQueueService _alertQueue;
    private readonly IWidgetService _widgetService;

    public PollBeganBroadcastHandler(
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

    public async Task HandleAsync(PollBeganEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        PollBeganAlertDto dto = PollAlertMapper.Began(@event);

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "poll_begin",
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
            "poll_begin",
            dto,
            @event.EventId.ToString(),
            ct
        );
    }
}

/// <summary>Broadcasts a running poll's vote tallies (<c>channel.poll.progress</c>) to dashboard clients AND,
/// identically, to overlay widgets + the feed.</summary>
public sealed class PollProgressBroadcastHandler : IEventHandler<PollProgressEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IApplicationDbContext _db;
    private readonly IWidgetNotifier _widgets;
    private readonly IAlertQueueService _alertQueue;
    private readonly IWidgetService _widgetService;

    public PollProgressBroadcastHandler(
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

    public async Task HandleAsync(PollProgressEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        PollProgressAlertDto dto = PollAlertMapper.Progress(@event);

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "poll_progress",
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
            "poll_progress",
            dto,
            @event.EventId.ToString(),
            ct
        );
    }
}

/// <summary>Broadcasts a poll's terminal result (<c>channel.poll.end</c>) to dashboard clients AND, identically,
/// to overlay widgets + the feed.</summary>
public sealed class PollEndedBroadcastHandler : IEventHandler<PollEndedEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IApplicationDbContext _db;
    private readonly IWidgetNotifier _widgets;
    private readonly IAlertQueueService _alertQueue;
    private readonly IWidgetService _widgetService;

    public PollEndedBroadcastHandler(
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

    public async Task HandleAsync(PollEndedEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        PollEndedAlertDto dto = PollAlertMapper.Ended(@event);

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "poll_end",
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
            "poll_end",
            dto,
            @event.EventId.ToString(),
            ct
        );
    }
}
