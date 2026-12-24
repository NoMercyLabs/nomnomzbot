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
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Widgets;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>
/// Fans a channel domain event out to the overlay widgets (OBS browser-sources) that subscribe to it — the link
/// from a domain event to an on-stream alert over <c>OverlayHub</c>. The routing decision lives in
/// <see cref="WidgetAlertRouting"/>; this is the shared db-read + push. The transient user-facing alerts
/// (follow/sub/cheer/raid/gift/resub/reward/role/shoutout/ban/hype-train) route through this via
/// <see cref="OverlayAlertBroadcast"/>, which pushes the SAME decorated dto the dashboard gets — so a widget never
/// sees a thinner payload than the dashboard. Standing displays with no dashboard-enriched equivalent (now-playing)
/// keep their own handler below.
///
/// This is also the SINGLE choke point that every one of those pushes goes through, so it is where a verbatim
/// <see cref="RenderedAlertCapture"/> row is written — the foundation for a later "Replay" action on the dashboard
/// activity feed (S-REPLAY-ENDPOINT): re-broadcasting the captured payload byte-for-byte, never re-deriving it,
/// so replay can never double-run a persistent side effect (currency grants, loyalty points, reward fulfillment)
/// that already ran once when the origin event fired.
/// </summary>
internal static class WidgetAlertDispatch
{
    public static async Task RouteAsync(
        IApplicationDbContext db,
        IWidgetNotifier notifier,
        Guid broadcasterId,
        string eventType,
        object data,
        // S059b: the auto-provisioned "alerts" system surface's widget id, or null when this event type
        // never reaches it (e.g. now_playing/track_saved_changed). Its own delivery is attempted by
        // OverlayAlertBroadcast's AlertQueueService.EnqueueAsync call BEFORE this method runs — excluding
        // it here is what stops that same widget id from being pushed a second time over the identical
        // OverlayHub group. Every OTHER subscribed widget (goal_bar, event_ticker, custom alert widgets)
        // still gets its push exactly as before.
        Guid? excludeWidgetId,
        string? channelEventId,
        CancellationToken cancellationToken
    )
    {
        if (broadcasterId == Guid.Empty)
            return;

        List<Widget> widgets = await ChannelWidgetsAsync(db, broadcasterId, cancellationToken);

        List<Widget> subscribers = WidgetAlertRouting.Subscribers(widgets, eventType).ToList();

        // Push to every subscribed browser source FIRST — before the replay-log write below. The capture is
        // a fire-and-record concern for the dashboard's later "Replay" action; it has no bearing on what the
        // viewer sees on stream, but its own SaveChanges + prune-select + prune-delete are three synchronous
        // DB round-trips. Gating the SignalR push behind those added real, measurable latency to every widget
        // push — on the SelfHostLite/SQLite dev+default profile, single-writer contention makes it worse
        // still — while the sibling automation stream (AutomationEventBridgeHandler, S-OWN15) fans the exact
        // same tick out to the Stream Deck plugin's `song.changed` subscribers with zero DB access, landing
        // first every time. Reordering costs nothing: the capture is still written every tick it always was,
        // just after the thing a human is actually watching for.
        //
        // The capture below still reflects EVERY subscriber (including the alerts surface, via `subscribers`)
        // even though the excluded widget is skipped HERE — the capture is a record of what the channel's
        // widgets were subscribed to, not of which SignalR calls this method personally made.
        await PushAsync(
            notifier,
            broadcasterId,
            subscribers.Where(w => w.Id != excludeWidgetId),
            eventType,
            data,
            cancellationToken
        );

        // Same exclusion DashboardController.GetActivity applies to the feed itself (chat never shows there) —
        // applied here too, one step earlier: a shared per-broadcaster ring buffer that also captured
        // "ChatMessage" filled its 40 slots with ordinary chat traffic within seconds on any active channel,
        // evicting the rare, valuable alert capture (a follow/sub/raid) a streamer actually wanted to replay
        // before they ever got the chance to click Replay. Every other event type keeps capturing exactly as
        // before (including a null channelEventId — e.g. a free chat-command TTS utterance is still logged,
        // just never reachable by ReplayActivity's exact-id lookup); chat alone is excluded, since it is the
        // one type that both fires at chat volume AND carries a real (never matchable) correlating id.
        // Standing state (custom.*, sr_queue, now_playing) is excluded for the same reason, to the same effect:
        // a re-pushed value would evict the real alerts and replay nothing worth replaying.
        // A test fire (WidgetTestSamples) is a preview: it is never captured, so it can never be replayed from
        // the activity feed as if it had happened.
        if (
            subscribers.Count > 0
            && !WidgetTestSamples.IsTestPayload(data)
            && eventType != "ChatMessage"
            && !RenderedAlertCaptureLog.IsStandingState(eventType)
        )
            await RenderedAlertCaptureLog.AppendAsync(
                db,
                broadcasterId,
                eventType,
                data,
                channelEventId,
                cancellationToken
            );
    }

    /// <summary>
    /// Pushes <paramref name="data"/> to every widget that subscribes to <paramref name="eventType"/>, with no
    /// replay capture: for events that reach widgets from the generic feed's sources (journal, event responses).
    /// </summary>
    public static async Task PushToSubscribersAsync(
        IApplicationDbContext db,
        IWidgetNotifier notifier,
        Guid broadcasterId,
        string eventType,
        object data,
        CancellationToken cancellationToken
    )
    {
        if (broadcasterId == Guid.Empty)
            return;

        List<Widget> widgets = await ChannelWidgetsAsync(db, broadcasterId, cancellationToken);

        await PushAsync(
            notifier,
            broadcasterId,
            WidgetAlertRouting.Subscribers(widgets, eventType),
            eventType,
            data,
            cancellationToken
        );
    }

    // A linked channel's request pushes to the config owner's widgets, which its own tenant filter would hide.
    private static Task<List<Widget>> ChannelWidgetsAsync(
        IApplicationDbContext db,
        Guid channelId,
        CancellationToken cancellationToken
    ) =>
        db
            .Widgets.IgnoreQueryFilters()
            .Where(widget => widget.BroadcasterId == channelId && widget.DeletedAt == null)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// The one widget push both a live alert and a replayed capture go through: <paramref name="data"/> to each
    /// of <paramref name="widgets"/> over its OverlayHub group. Returns how many pushes were made.
    /// </summary>
    public static async Task<int> PushAsync(
        IWidgetNotifier notifier,
        Guid broadcasterId,
        IEnumerable<Widget> widgets,
        string eventType,
        object data,
        CancellationToken cancellationToken
    )
    {
        int pushed = 0;
        bool isTest = WidgetTestSamples.IsTestPayload(data);
        foreach (Widget widget in widgets)
        {
            await notifier.SendWidgetEventAsync(
                broadcasterId.ToString(),
                widget.Id.ToString(),
                new(widget.Id.ToString(), eventType, data, isTest),
                cancellationToken
            );
            pushed++;
        }

        return pushed;
    }
}

/// <summary>
/// Playback change → the persistent <c>now_playing</c> overlay widget (music-sr.md). Unlike the transient alerts,
/// this drives a standing now-playing display the browser-source keeps on screen until the next change, and it has
/// no richer dashboard-enriched equivalent (the dashboard music-state push carries the same track name), so it keeps
/// its own flattened handler rather than routing through <see cref="OverlayAlertBroadcast"/>.
/// </summary>
public sealed class WidgetNowPlayingHandler(
    IApplicationDbContext db,
    IWidgetNotifier notifier,
    IMusicHistoryReader history
) : IEventHandler<PlaybackStateChangedEvent>, IEventHandler<SongChangeForecastEvent>
{
    /// <summary>The forecast next song, shown from zero at the predicted end; the confirmed change corrects it.</summary>
    Task IEventHandler<SongChangeForecastEvent>.HandleAsync(
        SongChangeForecastEvent @event,
        CancellationToken cancellationToken
    ) => HandleAsync(@event.ToPlaybackState(), cancellationToken);

    public async Task HandleAsync(
        PlaybackStateChangedEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        // The requester's stored chat color; null when nobody requested the track or no color is stored,
        // so the overlay falls back to its own token color.
        string? requesterColor = null;
        if (@event.RequestedBy is not null)
        {
            Dictionary<string, RequesterIdentityDto> requesters =
                await history.ResolveRequestersAsync([@event.RequestedBy], cancellationToken);
            requesterColor = requesters.GetValueOrDefault(@event.RequestedBy)?.Color;
        }

        await WidgetAlertDispatch.RouteAsync(
            db,
            notifier,
            @event.BroadcasterId,
            "now_playing",
            new NowPlayingWidgetPayload(
                @event.IsPlaying,
                @event.TrackName,
                @event.Artist,
                @event.AlbumArtUrl,
                @event.Provider,
                @event.TrackUri,
                @event.DurationMs,
                @event.ProgressMs,
                @event.ObservedAt,
                // Null (never "") when the streamer started the track: the overlay then shows no requester row.
                @event.RequestedBy,
                requesterColor
            ),
            // Never routes to the alert queue — this is a standing snapshot, not an on-air alert.
            excludeWidgetId: null,
            // Standing music-state snapshot, not a ChannelEvent-backed feed item.
            channelEventId: null,
            cancellationToken
        );
    }
}

/// <summary>
/// A track saved/unsaved (liked/unliked) → the <c>now_playing</c> overlay's heart-pulse animation. Transient,
/// unlike the standing <see cref="WidgetNowPlayingHandler"/> snapshot — fired once per like/unlike, not
/// re-sent on every reload.
/// </summary>
public sealed class WidgetTrackSavedHandler(IApplicationDbContext db, IWidgetNotifier notifier)
    : IEventHandler<TrackSavedChangedEvent>
{
    public Task HandleAsync(
        TrackSavedChangedEvent @event,
        CancellationToken cancellationToken = default
    ) =>
        WidgetAlertDispatch.RouteAsync(
            db,
            notifier,
            @event.BroadcasterId,
            "track_saved_changed",
            new TrackSavedWidgetPayload(
                @event.TrackUri,
                @event.TrackName,
                @event.Artist,
                @event.IsSaved
            ),
            // Never routes to the alert queue — a widget-animation trigger, not an on-air alert.
            excludeWidgetId: null,
            // Transient music-widget animation trigger, not a ChannelEvent-backed feed item.
            channelEventId: null,
            cancellationToken
        );
}
