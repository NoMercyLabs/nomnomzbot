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
using NomNomzBot.Domain.Stream.Events;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>Broadcasts incoming raid alerts to the dashboard AND, identically, to overlay widgets + the feed.</summary>
public sealed class RaidBroadcastHandler : IEventHandler<RaidEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IApplicationDbContext _db;
    private readonly IWidgetNotifier _widgets;
    private readonly IAlertQueueService _alertQueue;
    private readonly IWidgetService _widgetService;
    private readonly IHeldTextService? _heldText;

    internal const string HeldNamePlaceholder = "A raiding channel";

    public RaidBroadcastHandler(
        IDashboardNotifier notifier,
        IApplicationDbContext db,
        IWidgetNotifier widgets,
        IAlertQueueService alertQueue,
        IWidgetService widgetService,
        IHeldTextService? heldText = null
    )
    {
        _heldText = heldText;
        _notifier = notifier;
        _db = db;
        _widgets = widgets;
        _alertQueue = alertQueue;
        _widgetService = widgetService;
    }

    public async Task HandleAsync(RaidEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        bool nameHeld = await IsNameHeldAsync(@event, ct);
        string displayName = nameHeld ? HeldNamePlaceholder : @event.FromDisplayName;

        RaidAlertDto dto = new(
            @event.FromUserId,
            displayName,
            nameHeld ? string.Empty : @event.FromLogin,
            @event.ViewerCount
        );

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "raid",
            dto,
            ct,
            userId: @event.FromUserId,
            userDisplayName: displayName,
            source: @event
        );

        if (nameHeld)
            return;

        await OverlayAlertBroadcast.ToOverlaysAsync(
            _db,
            _widgets,
            _alertQueue,
            _widgetService,
            @event.BroadcasterId,
            AuthEnums.Platform.Twitch,
            "raid",
            dto,
            @event.EventId.ToString(),
            ct
        );
    }

    private async Task<bool> IsNameHeldAsync(RaidEvent @event, CancellationToken ct)
    {
        if (_heldText is null)
            return false;

        foreach (string name in new[] { @event.FromDisplayName, @event.FromLogin })
        {
            if (
                !string.IsNullOrWhiteSpace(name)
                && await _heldText.IsTextHeldAsync(
                    @event.BroadcasterId,
                    @event.FromUserId,
                    name,
                    ct,
                    @event.OccurredAt
                )
            )
                return true;
        }

        return false;
    }
}
