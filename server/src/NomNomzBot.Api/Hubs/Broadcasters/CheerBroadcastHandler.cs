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
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>Broadcasts cheer/bits alerts to the dashboard AND, identically, to overlay widgets + the feed.</summary>
public sealed class CheerBroadcastHandler : IEventHandler<CheerEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IApplicationDbContext _db;
    private readonly IWidgetNotifier _widgets;
    private readonly IAlertQueueService _alertQueue;
    private readonly IWidgetService _widgetService;
    private readonly IHeldTextService? _heldText;

    public CheerBroadcastHandler(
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

    public async Task HandleAsync(CheerEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        bool messageHeld =
            _heldText is not null
            && @event is { Provider: AuthEnums.Platform.Twitch, IsAnonymous: false }
            && !string.IsNullOrWhiteSpace(@event.Message)
            && await _heldText.IsTextHeldAsync(
                @event.BroadcasterId,
                @event.UserId,
                @event.Message,
                ct,
                @event.OccurredAt
            );

        CheerAlertDto dto = new(
            @event.IsAnonymous ? null : @event.UserId,
            @event.IsAnonymous ? "Anonymous" : @event.UserDisplayName,
            @event.Bits,
            messageHeld ? string.Empty : @event.Message,
            @event.IsAnonymous,
            @event.ImageUrl,
            @event.Provider
        )
        {
            AmountDisplay = @event.AmountDisplay,
        };

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "cheer",
            dto,
            ct,
            userId: @event.IsAnonymous ? null : @event.UserId,
            userDisplayName: @event.IsAnonymous ? "Anonymous" : @event.UserDisplayName,
            source: @event
        );

        // Only the overlays are told, because only they rank. The viewer chat must not learn who opted out.
        bool leaderboardHidden =
            !@event.IsAnonymous
            && (await _db.HiddenFromOverlaysAsync(@event.BroadcasterId, ct)).HasAccount(
                @event.Provider,
                @event.UserId
            );

        await OverlayAlertBroadcast.ToOverlaysAsync(
            _db,
            _widgets,
            _alertQueue,
            _widgetService,
            @event.BroadcasterId,
            @event.Provider,
            "cheer",
            dto with
            {
                LeaderboardHidden = leaderboardHidden,
            },
            @event.EventId.ToString(),
            ct
        );
    }
}
