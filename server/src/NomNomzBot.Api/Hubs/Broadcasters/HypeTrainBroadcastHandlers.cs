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
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Alerts.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Community.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>
/// Maps the shared hype train contribution shape onto its hub DTO — reused by the broadcasters below. The full DTO
/// (level/progress/goal PLUS the top-contribution list and expiry) is what both the dashboard and the overlays now
/// receive: the persistent hype-train overlay meter no longer gets a thinner flattened payload than the dashboard.
/// </summary>
internal static class HypeTrainAlertMapper
{
    /// <summary>The contributors in Twitch's order, without anyone who opted out of the channel's leaderboards.</summary>
    public static async Task<IReadOnlyList<HypeTrainContributionDto>> MapContributionsAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        IReadOnlyList<HypeTrainContribution> contributions,
        CancellationToken ct
    )
    {
        if (contributions.Count == 0)
            return [];

        HiddenPeople hidden = await db.HiddenFromBoardsAsync(broadcasterId, ct);
        return
        [
            .. contributions
                .Where(contribution =>
                    !hidden.HasAccount(AuthEnums.Platform.Twitch, contribution.UserId)
                )
                .Select(contribution => new HypeTrainContributionDto(
                    contribution.UserId,
                    contribution.UserLogin,
                    contribution.UserDisplayName,
                    contribution.Type,
                    contribution.Total
                )),
        ];
    }
}

/// <summary>Broadcasts a hype train starting (<c>channel.hype_train.begin</c>) to the dashboard AND the overlay meter.</summary>
public sealed class HypeTrainBeganBroadcastHandler : IEventHandler<HypeTrainBeganEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IApplicationDbContext _db;
    private readonly IWidgetNotifier _widgets;
    private readonly IAlertQueueService _alertQueue;
    private readonly IWidgetService _widgetService;

    public HypeTrainBeganBroadcastHandler(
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

    public async Task HandleAsync(HypeTrainBeganEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        HypeTrainBeganAlertDto dto = new(
            @event.HypeTrainId,
            @event.Level,
            @event.Total,
            @event.Progress,
            @event.Goal,
            await HypeTrainAlertMapper.MapContributionsAsync(
                _db,
                @event.BroadcasterId,
                @event.TopContributions,
                ct
            ),
            @event.ExpiresAt
        );

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "hype_train_begin",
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
            "hype_train_begin",
            dto,
            @event.EventId.ToString(),
            ct
        );
    }
}

/// <summary>Broadcasts a hype train progress tick (<c>channel.hype_train.progress</c>) to the dashboard AND the overlay meter.</summary>
public sealed class HypeTrainProgressBroadcastHandler : IEventHandler<HypeTrainProgressEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IApplicationDbContext _db;
    private readonly IWidgetNotifier _widgets;
    private readonly IAlertQueueService _alertQueue;
    private readonly IWidgetService _widgetService;

    public HypeTrainProgressBroadcastHandler(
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

    public async Task HandleAsync(HypeTrainProgressEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        HypeTrainProgressAlertDto dto = new(
            @event.HypeTrainId,
            @event.Level,
            @event.Total,
            @event.Progress,
            @event.Goal,
            await HypeTrainAlertMapper.MapContributionsAsync(
                _db,
                @event.BroadcasterId,
                @event.TopContributions,
                ct
            ),
            @event.ExpiresAt
        );

        await StoreLevelUpAsync(@event, ct);

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "hype_train_progress",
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
            "hype_train_progress",
            dto,
            @event.EventId.ToString(),
            ct
        );
    }

    // A train ticks many times per level. Only a new level is a chat line, so only a new level is stored.
    private async Task StoreLevelUpAsync(HypeTrainProgressEvent @event, CancellationToken ct)
    {
        string? lastRow = await _db
            .ChannelEvents.Where(row =>
                row.ChannelId == @event.BroadcasterId
                && (
                    row.Type == StoredChatEvents.HypeTrainBegin
                    || row.Type == StoredChatEvents.HypeTrainProgress
                )
            )
            .OrderByDescending(row => row.CreatedAt)
            .Select(row => row.Data)
            .FirstOrDefaultAsync(ct);
        ChannelEventData last = ChannelEventData.Parse(lastRow);
        if (
            last.Text(StoredChatEvents.HypeTrainIdKey) == @event.HypeTrainId
            && last.Number(StoredChatEvents.HypeTrainLevelKey) >= @event.Level
        )
            return;

        await ChannelEventLog.StoreAsync(
            _db,
            @event,
            StoredChatEvents.HypeTrainProgress,
            new Dictionary<string, object>
            {
                [StoredChatEvents.HypeTrainIdKey] = @event.HypeTrainId,
                [StoredChatEvents.HypeTrainLevelKey] = @event.Level,
            },
            ct
        );
    }
}

/// <summary>Broadcasts a hype train's final level (<c>channel.hype_train.end</c>) to the dashboard AND the overlay meter.</summary>
public sealed class HypeTrainEndedBroadcastHandler : IEventHandler<HypeTrainEndedEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IApplicationDbContext _db;
    private readonly IWidgetNotifier _widgets;
    private readonly IAlertQueueService _alertQueue;
    private readonly IWidgetService _widgetService;

    public HypeTrainEndedBroadcastHandler(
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

    public async Task HandleAsync(HypeTrainEndedEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        HypeTrainEndedAlertDto dto = new(
            @event.HypeTrainId,
            @event.Level,
            @event.Total,
            await HypeTrainAlertMapper.MapContributionsAsync(
                _db,
                @event.BroadcasterId,
                @event.TopContributions,
                ct
            ),
            @event.EndedAt
        );

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "hype_train_end",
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
            "hype_train_end",
            dto,
            @event.EventId.ToString(),
            ct
        );
    }
}
