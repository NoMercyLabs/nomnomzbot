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

using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Alerts.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Community.Events;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Widgets;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// Proves <c>WidgetAlertDispatch.RouteAsync</c> captures the exact widget-event push it makes — the
/// S-REPLAY-CAPTURE foundation a later replay endpoint re-broadcasts verbatim (never re-deriving a
/// persistent side effect like a currency grant). <see cref="WidgetNowPlayingHandlerTests"/> exercises
/// the same dispatch path; this suite asserts on the captured row's own content, not just its existence.
/// </summary>
public sealed class WidgetAlertCaptureTests
{
    [Fact]
    public async Task Dispatch_to_a_subscribed_widget_captures_the_exact_event_type_and_payload_pushed()
    {
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        Widget alertBox = new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = channel,
            Name = "Alert box",
            IsEnabled = true,
            EventSubscriptions = ["follow"],
        };
        db.Widgets.Add(alertBox);
        await db.SaveChangesAsync();

        await WidgetAlertDispatch.RouteAsync(
            db,
            widgets,
            channel,
            "follow",
            new { user = "PogChamp42", followedAt = "2026-08-29T12:00:00Z" },
            excludeWidgetId: null,
            channelEventId: null,
            CancellationToken.None
        );

        RenderedAlertCapture capture = await db.RenderedAlertCaptures.SingleAsync(c =>
            c.BroadcasterId == channel
        );
        capture.EventType.Should().Be("follow");

        JsonElement payload = JsonSerializer.SerializeToElement(
            JsonSerializer.Deserialize<JsonElement>(capture.Payload),
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }
        );
        payload.GetProperty("user").GetString().Should().Be("PogChamp42");
        payload.GetProperty("followedAt").GetString().Should().Be("2026-08-29T12:00:00Z");
    }

    [Fact]
    public async Task Standing_state_pushes_never_push_real_alerts_out_of_the_capture_store()
    {
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        db.Widgets.Add(
            new()
            {
                Id = Guid.NewGuid(),
                BroadcasterId = channel,
                Name = "Everything",
                IsEnabled = true,
                EventSubscriptions = ["follow", "custom.heartrate", "sr_queue", "now_playing"],
            }
        );
        await db.SaveChangesAsync();

        for (int i = 0; i < 3; i++)
            await WidgetAlertDispatch.RouteAsync(
                db,
                widgets,
                channel,
                "follow",
                new { user = $"follower{i}" },
                excludeWidgetId: null,
                channelEventId: null,
                CancellationToken.None
            );
        for (int i = 0; i < 50; i++)
            await WidgetAlertDispatch.RouteAsync(
                db,
                widgets,
                channel,
                "custom.heartrate",
                new { bpm = 60 + i },
                excludeWidgetId: null,
                channelEventId: null,
                CancellationToken.None
            );
        await WidgetAlertDispatch.RouteAsync(
            db,
            widgets,
            channel,
            "sr_queue",
            new { count = 2 },
            excludeWidgetId: null,
            channelEventId: null,
            CancellationToken.None
        );
        await WidgetAlertDispatch.RouteAsync(
            db,
            widgets,
            channel,
            "now_playing",
            new { track = "x" },
            excludeWidgetId: null,
            channelEventId: null,
            CancellationToken.None
        );

        List<string> types = await db
            .RenderedAlertCaptures.Where(c => c.BroadcasterId == channel)
            .Select(c => c.EventType)
            .ToListAsync();
        types.Should().Equal("follow", "follow", "follow");
    }

    [Fact]
    public async Task Dispatch_with_no_subscribing_widget_captures_nothing()
    {
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();

        await WidgetAlertDispatch.RouteAsync(
            db,
            widgets,
            channel,
            "follow",
            new { user = "Unheard" },
            excludeWidgetId: null,
            channelEventId: null,
            CancellationToken.None
        );

        (await db.RenderedAlertCaptures.CountAsync(c => c.BroadcasterId == channel)).Should().Be(0);
    }

    [Fact]
    public async Task Captures_cover_the_listed_streams_and_only_the_oldest_beyond_them_are_pruned()
    {
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        Widget alertBox = new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = channel,
            Name = "Alert box",
            IsEnabled = true,
            EventSubscriptions = ["follow"],
        };
        db.Widgets.Add(alertBox);
        await db.SaveChangesAsync();

        Task PushAsync(string user) =>
            WidgetAlertDispatch.RouteAsync(
                db,
                widgets,
                channel,
                "follow",
                new { user },
                excludeWidgetId: null,
                channelEventId: null,
                CancellationToken.None
            );
        Task<bool> KeptAsync(string user) =>
            db.RenderedAlertCaptures.AnyAsync(c =>
                c.BroadcasterId == channel && c.Payload.Contains($"{user}\"")
            );

        // A busy stream: alert 1 of 41 must still be there to replay.
        for (int i = 0; i < 41; i++)
            await PushAsync($"user{i}");
        (await KeptAsync("user0")).Should().BeTrue();

        db.RenderedAlertCaptures.AddRange(
            Enumerable
                .Range(41, RenderedAlertCaptureLog.MaxCapturesPerBroadcaster - 41)
                .Select(i => new RenderedAlertCapture
                {
                    BroadcasterId = channel,
                    EventType = "follow",
                    Payload = $"{{\"user\":\"user{i}\"}}",
                })
        );
        await db.SaveChangesAsync();
        await PushAsync("latest");

        int remaining = await db.RenderedAlertCaptures.CountAsync(c => c.BroadcasterId == channel);
        remaining.Should().Be(RenderedAlertCaptureLog.MaxCapturesPerBroadcaster);
        (await KeptAsync("user0")).Should().BeFalse();
        (await KeptAsync("latest")).Should().BeTrue();
    }

    /// <summary>
    /// The prune orders rows by CreatedAt, then by Id, and trusts Id to follow creation order. A plain
    /// Guid.CreateVersion7 only orders to the millisecond; inside one millisecond the rest is random, so two
    /// captures made in the same millisecond could prune the newer one. A burst of captures, all made within a
    /// few milliseconds, must sort by Id exactly in the order they were created.
    /// </summary>
    [Fact]
    public void Capture_ids_sort_in_creation_order_even_inside_one_millisecond()
    {
        List<Guid> created = [];
        for (int i = 0; i < 5000; i++)
            created.Add(new RenderedAlertCapture().Id);

        List<Guid> sortedByGuid = created.Order().ToList();
        sortedByGuid.Should().Equal(created);

        // SQLite stores a Guid as text; Postgres compares the 16 bytes. Both must agree with creation order.
        List<string> sortedByText = created
            .Select(g => g.ToString())
            .Order(StringComparer.Ordinal)
            .ToList();
        sortedByText.Should().Equal(created.Select(g => g.ToString()));
        List<byte[]> bytes = created.Select(g => g.ToByteArray(bigEndian: true)).ToList();
        for (int i = 1; i < bytes.Count; i++)
            bytes[i - 1].AsSpan().SequenceCompareTo(bytes[i]).Should().BeNegative();
    }

    /// <summary>
    /// The regression this guards: a shared per-broadcaster ring buffer that also captured "ChatMessage" filled
    /// its 40-slot window with ordinary chat traffic within seconds on any active channel, evicting the rare,
    /// valuable alert (a follow/sub/raid) a streamer actually wanted to replay before they ever clicked Replay
    /// — reported live as "it was not just this event that refused, it was all of them". ChatMessage is never
    /// captured at all now, however many widgets subscribe to it, so a real alert survives.
    /// </summary>
    [Fact]
    public async Task ChatMessage_is_never_captured_even_with_a_subscribed_widget_and_a_real_correlating_id()
    {
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        db.Widgets.Add(
            new()
            {
                Id = Guid.NewGuid(),
                BroadcasterId = channel,
                Name = "Chat box",
                IsEnabled = true,
                EventSubscriptions = ["ChatMessage"],
            }
        );
        await db.SaveChangesAsync();

        // A hundred chat messages, each with a real correlating id, must not consume a single capture slot.
        for (int i = 0; i < 100; i++)
            await WidgetAlertDispatch.RouteAsync(
                db,
                widgets,
                channel,
                "ChatMessage",
                new { message = $"msg{i}" },
                excludeWidgetId: null,
                channelEventId: Guid.NewGuid().ToString(),
                CancellationToken.None
            );

        (await db.RenderedAlertCaptures.CountAsync(c => c.BroadcasterId == channel)).Should().Be(0);
    }

    /// <summary>
    /// S-OWN15 regression: the overlay push must reach the widget BEFORE the replay-log write (SaveChanges +
    /// prune-select + prune-delete) — three synchronous DB round-trips the Stream Deck plugin's automation
    /// stream never pays (<c>AutomationEventBridgeHandler</c> is pure in-memory fan-out), which is why the
    /// Spotify overlay widget visibly lagged the plugin even though both consume the same 1s-cadence
    /// <c>PlaybackStateChangedEvent</c>. Proven by asserting, from inside the notifier's own push, that the
    /// capture row does not exist yet — if RouteAsync ever regresses to capture-then-push, this fails.
    /// </summary>
    [Fact]
    public async Task Widget_push_happens_before_the_replay_capture_write_lands()
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        db.Widgets.Add(
            new()
            {
                Id = Guid.NewGuid(),
                BroadcasterId = channel,
                Name = "Alert box",
                IsEnabled = true,
                EventSubscriptions = ["follow"],
            }
        );
        await db.SaveChangesAsync();

        bool captureExistedAtPushTime = true;
        bool pushObserved = false;
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        widgets
            .SendWidgetEventAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<WidgetEventDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ =>
            {
                pushObserved = true;
                captureExistedAtPushTime = db.RenderedAlertCaptures.Any(c =>
                    c.BroadcasterId == channel
                );
                return Task.CompletedTask;
            });

        await WidgetAlertDispatch.RouteAsync(
            db,
            widgets,
            channel,
            "follow",
            new { user = "PogChamp42" },
            excludeWidgetId: null,
            channelEventId: null,
            CancellationToken.None
        );

        pushObserved.Should().BeTrue();
        captureExistedAtPushTime.Should().BeFalse();
        // The capture still lands — just after the push, not before it.
        (await db.RenderedAlertCaptures.CountAsync(c => c.BroadcasterId == channel))
            .Should()
            .Be(1);
    }

    /// <summary>S-REPLAY-CORRELATION's done-when proof: a real alert (FollowEvent, routed through the actual
    /// FollowBroadcastHandler — not a raw RouteAsync call) whose EventId matches a real, independently-seeded
    /// ChannelEvent row (the same convergent id TwitchAlertHandlerBase/TwitchChannelEventLogProjection key their
    /// rows by) produces a RenderedAlertCapture that is queryable BY THAT CHANNELEVENT.ID — a real join against
    /// the ChannelEvents table, not string equality in isolation — and carries the right payload. Type+recency
    /// alone could never answer "which capture came from THIS activity-feed item"; this proves the exact-id path.
    /// </summary>
    [Fact]
    public async Task Follow_alert_capture_is_queryable_by_the_ChannelEvent_row_that_produced_it()
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        Guid followEventId = Guid.CreateVersion7();
        string channelEventId = followEventId.ToString();

        // The activity-feed row the replay button will live next to (DashboardController.GetActivity),
        // written independently of the broadcast handler — exactly as TwitchAlertHandlerBase does today,
        // keyed by the SAME domain-event EventId.
        db.ChannelEvents.Add(
            new()
            {
                Id = channelEventId,
                ChannelId = channel,
                Type = "channel.follow",
                Data = "{}",
            }
        );
        db.Widgets.Add(
            new()
            {
                Id = Guid.NewGuid(),
                BroadcasterId = channel,
                Name = "Alert box",
                IsEnabled = true,
                EventSubscriptions = ["follow"],
            }
        );
        await db.SaveChangesAsync();

        FollowBroadcastHandler handler = new(
            Substitute.For<IDashboardNotifier>(),
            Substitute.For<IHubUserEnricher>(),
            db,
            Substitute.For<IWidgetNotifier>(),
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );
        FollowEvent followEvent = new()
        {
            EventId = followEventId,
            BroadcasterId = channel,
            UserId = "999",
            UserDisplayName = "PogChamp42",
            UserLogin = "pogchamp42",
            FollowedAt = DateTimeOffset.UtcNow,
        };

        await handler.HandleAsync(followEvent, CancellationToken.None);

        // The lookup replay needs: given the ChannelEvent.Id from the activity feed, find its capture(s).
        // Joins through the real ChannelEvents table, not a string comparison against a literal.
        ChannelEvent feedRow = await db.ChannelEvents.SingleAsync(e => e.ChannelId == channel);
        RenderedAlertCapture capture = await db.RenderedAlertCaptures.SingleAsync(c =>
            c.BroadcasterId == channel && c.ChannelEventId == feedRow.Id
        );
        capture.EventType.Should().Be("follow");

        // Stored in the hub's camelCase wire form, so a replay sends what the live push sent.
        JsonElement payload = JsonSerializer.Deserialize<JsonElement>(capture.Payload);
        payload.GetProperty("displayName").GetString().Should().Be("PogChamp42");

        // Same lookup surfaced by ChannelEventId alone (what the replay endpoint actually queries by) — not
        // type+recency, which is the gap this slice closes.
        (await db.RenderedAlertCaptures.CountAsync(c => c.ChannelEventId == channelEventId))
            .Should()
            .Be(1);
    }
}
