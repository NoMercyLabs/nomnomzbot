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
using NomNomzBot.Application.Alerts.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Supporters.Events;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Widgets.EventHandlers;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>
/// Proves the supporter-event -> overlay routing gap (S058b) is closed: a real, backend-published
/// <see cref="SupporterEventReceived"/> reaches every enabled widget subscribed to its
/// <c>supporter.&lt;kind&gt;</c> event type, over the real <see cref="IWidgetEventNotifier"/> seam — with the
/// exact widget id, event type, and payload shape (<see cref="SupporterAlertPayload"/>) that
/// <c>alerts.vue</c>/<c>event_ticker.vue</c> now read, not merely "the notifier was called".
/// </summary>
public sealed class SupporterWidgetEventHandlerTests
{
    private static readonly Guid Broadcaster = Guid.Parse("0192b000-0000-7000-8000-0000000000d1");
    private static readonly Guid OtherBroadcaster = Guid.Parse(
        "0192b000-0000-7000-8000-0000000000d2"
    );

    private readonly IWidgetEventNotifier _overlay = Substitute.For<IWidgetEventNotifier>();
    private readonly IAlertQueueService _alertQueue = Substitute.For<IAlertQueueService>();
    private readonly IWidgetService _widgetService = Substitute.For<IWidgetService>();

    public SupporterWidgetEventHandlerTests()
    {
        // The alerts system surface never resolves to a real widget in these tests (S058b's routing predicate
        // is the thing under test here, not S059's queue) — EnsureSystemWidgetAsync failing is handled the
        // same way a genuinely absent surface would be: nothing is excluded from the fan-out.
        _widgetService
            .EnsureSystemWidgetAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<WidgetDetail>("no surface", "NOT_FOUND"));
    }

    private static Widget NewWidget(
        Guid broadcasterId,
        bool enabled,
        params string[] subscriptions
    ) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = broadcasterId,
            Name = "test-widget",
            IsEnabled = enabled,
            EventSubscriptions = [.. subscriptions],
        };

    private static async Task SeedChannelAsync(
        WidgetSqliteTestDatabase database,
        Guid channelId,
        Guid? ownerUserId = null,
        string provider = AuthEnums.Platform.Twitch
    )
    {
        await using WidgetTestDbContext db = database.NewContext();
        db.Channels.Add(
            new()
            {
                Id = channelId,
                Provider = provider,
                OwnerUserId = ownerUserId ?? Guid.CreateVersion7(),
                TwitchChannelId = channelId.ToString("N")[..12],
                Name = "teststreamer",
                NameNormalized = "teststreamer",
                OverlayToken = channelId.ToString("N"),
            }
        );
        await db.SaveChangesAsync();
    }

    private static SupporterEventReceived TipEvent(Guid broadcasterId) =>
        new()
        {
            BroadcasterId = broadcasterId,
            OccurredAt = DateTimeOffset.UtcNow,
            SourceKey = "kofi",
            Kind = "tip",
            SupporterDisplayName = "GenerousGoat",
            AmountMinor = 500,
            Currency = "USD",
            MessageText = "keep it up!",
            SupporterEventId = Guid.CreateVersion7(),
        };

    [Fact]
    public async Task Tip_event_pushes_the_real_payload_to_every_widget_subscribed_to_supporter_tip()
    {
        using WidgetSqliteTestDatabase db = WidgetSqliteTestDatabase.Open();
        await SeedChannelAsync(db, Broadcaster);
        await SeedChannelAsync(db, OtherBroadcaster);
        Widget alerts = NewWidget(Broadcaster, true, "supporter.tip", "follow");
        Widget ticker = NewWidget(Broadcaster, true, "supporter.tip");
        Widget notSubscribed = NewWidget(Broadcaster, true, "supporter.membership");
        Widget disabled = NewWidget(Broadcaster, false, "supporter.tip");
        Widget otherChannel = NewWidget(OtherBroadcaster, true, "supporter.tip");

        using (WidgetTestDbContext ctx = db.NewContext())
        {
            ctx.Widgets.AddRange(alerts, ticker, notSubscribed, disabled, otherChannel);
            await ctx.SaveChangesAsync();
        }

        using WidgetTestDbContext readCtx = db.NewContext();
        SupporterWidgetEventHandler handler = NewHandler(readCtx);

        await handler.HandleAsync(TipEvent(Broadcaster));

        await _overlay
            .Received(1)
            .SendWidgetEventAsync(
                Broadcaster,
                alerts.Id,
                "supporter.tip",
                Arg.Is<object?>(p => IsExpectedTipPayload(p)),
                Arg.Any<CancellationToken>()
            );
        await _overlay
            .Received(1)
            .SendWidgetEventAsync(
                Broadcaster,
                ticker.Id,
                "supporter.tip",
                Arg.Is<object?>(p => IsExpectedTipPayload(p)),
                Arg.Any<CancellationToken>()
            );
        await _overlay
            .DidNotReceive()
            .SendWidgetEventAsync(
                Broadcaster,
                notSubscribed.Id,
                Arg.Any<string>(),
                Arg.Any<object?>(),
                Arg.Any<CancellationToken>()
            );
        await _overlay
            .DidNotReceive()
            .SendWidgetEventAsync(
                Broadcaster,
                disabled.Id,
                Arg.Any<string>(),
                Arg.Any<object?>(),
                Arg.Any<CancellationToken>()
            );
        await _overlay
            .DidNotReceive()
            .SendWidgetEventAsync(
                OtherBroadcaster,
                otherChannel.Id,
                Arg.Any<string>(),
                Arg.Any<object?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Tip_event_of_the_youtube_channel_shows_on_the_twitch_channels_widgets_only()
    {
        using WidgetSqliteTestDatabase db = WidgetSqliteTestDatabase.Open();
        Widget twitchWidget = await SeedLinkedChannelsAsync(db);
        List<(Guid Channel, Guid Widget)> pushes = RecordPushes();
        await using WidgetTestDbContext context = db.NewContext();

        await NewHandler(context).HandleAsync(TipEvent(OtherBroadcaster));

        pushes.Should().Equal((Broadcaster, twitchWidget.Id));
        context.RenderedAlertCaptures.Count().Should().Be(1);
    }

    [Fact]
    public async Task Tip_event_of_a_locked_down_youtube_chat_shows_on_no_widget_and_leaves_no_replay()
    {
        using WidgetSqliteTestDatabase db = WidgetSqliteTestDatabase.Open();
        await SeedLinkedChannelsAsync(db);
        List<(Guid Channel, Guid Widget)> pushes = RecordPushes();
        _alertQueue.IsSilencedAsync(OtherBroadcaster, Arg.Any<CancellationToken>()).Returns(true);
        await using WidgetTestDbContext context = db.NewContext();

        await NewHandler(context).HandleAsync(TipEvent(OtherBroadcaster));

        pushes.Should().BeEmpty();
        context.RenderedAlertCaptures.Count().Should().Be(0);
    }

    /// <summary>A Twitch channel and a YouTube channel of one streamer, each with a widget that wants tips.</summary>
    private static async Task<Widget> SeedLinkedChannelsAsync(WidgetSqliteTestDatabase database)
    {
        Guid streamer = Guid.CreateVersion7();
        await SeedChannelAsync(database, Broadcaster, streamer);
        await SeedChannelAsync(database, OtherBroadcaster, streamer, AuthEnums.Platform.YouTube);
        Widget twitchWidget = NewWidget(Broadcaster, true, "supporter.tip");
        await using WidgetTestDbContext context = database.NewContext();
        context.Widgets.AddRange(twitchWidget, NewWidget(OtherBroadcaster, true, "supporter.tip"));
        await context.SaveChangesAsync();
        return twitchWidget;
    }

    private List<(Guid Channel, Guid Widget)> RecordPushes()
    {
        List<(Guid Channel, Guid Widget)> pushes = [];
        _overlay
            .SendWidgetEventAsync(default, default, default!, default)
            .ReturnsForAnyArgs(Task.CompletedTask)
            .AndDoes(call => pushes.Add((call.ArgAt<Guid>(0), call.ArgAt<Guid>(1))));
        return pushes;
    }

    private SupporterWidgetEventHandler NewHandler(WidgetTestDbContext context) =>
        new(context, _overlay, _alertQueue, _widgetService);

    [Theory]
    [InlineData("membership")]
    [InlineData("merch")]
    [InlineData("charity")]
    public async Task Every_supporter_kind_routes_to_its_own_supporter_dot_kind_event_type(
        string kind
    )
    {
        using WidgetSqliteTestDatabase db = WidgetSqliteTestDatabase.Open();
        await SeedChannelAsync(db, Broadcaster);
        Widget widget = NewWidget(Broadcaster, true, $"supporter.{kind}");
        using (WidgetTestDbContext ctx = db.NewContext())
        {
            ctx.Widgets.Add(widget);
            await ctx.SaveChangesAsync();
        }

        using WidgetTestDbContext readCtx = db.NewContext();
        SupporterWidgetEventHandler handler = NewHandler(readCtx);

        await handler.HandleAsync(
            new SupporterEventReceived
            {
                BroadcasterId = Broadcaster,
                OccurredAt = DateTimeOffset.UtcNow,
                SourceKey = "patreon",
                Kind = kind,
                SupporterDisplayName = "Someone",
                Tier = null,
                SupporterEventId = Guid.CreateVersion7(),
            }
        );

        await _overlay
            .Received(1)
            .SendWidgetEventAsync(
                Broadcaster,
                widget.Id,
                $"supporter.{kind}",
                Arg.Is<object?>(p => IsExpectedKindPayload(p, kind)),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_supporter_push_lands_in_the_capture_store_with_the_wire_payload()
    {
        using WidgetSqliteTestDatabase db = WidgetSqliteTestDatabase.Open();
        await SeedChannelAsync(db, Broadcaster);
        using (WidgetTestDbContext ctx = db.NewContext())
        {
            ctx.Widgets.Add(NewWidget(Broadcaster, true, "supporter.tip"));
            await ctx.SaveChangesAsync();
        }

        using WidgetTestDbContext readCtx = db.NewContext();
        SupporterWidgetEventHandler handler = NewHandler(readCtx);

        await handler.HandleAsync(TipEvent(Broadcaster));

        using WidgetTestDbContext verify = db.NewContext();
        List<RenderedAlertCapture> captures = verify
            .RenderedAlertCaptures.Where(c => c.BroadcasterId == Broadcaster)
            .ToList();
        RenderedAlertCapture capture = captures.Should().ContainSingle().Subject;
        capture.EventType.Should().Be("supporter.tip");
        JsonElement payload = JsonSerializer.Deserialize<JsonElement>(capture.Payload);
        payload.GetProperty("user").GetString().Should().Be("GenerousGoat");
        payload.GetProperty("amountMinor").GetInt64().Should().Be(500);
    }

    [Fact]
    public async Task A_supporter_push_with_no_subscribing_widget_captures_nothing()
    {
        using WidgetSqliteTestDatabase db = WidgetSqliteTestDatabase.Open();
        await SeedChannelAsync(db, Broadcaster);

        using WidgetTestDbContext readCtx = db.NewContext();
        SupporterWidgetEventHandler handler = NewHandler(readCtx);

        await handler.HandleAsync(TipEvent(Broadcaster));

        using WidgetTestDbContext verify = db.NewContext();
        verify.RenderedAlertCaptures.Count(c => c.BroadcasterId == Broadcaster).Should().Be(0);
    }

    private static bool IsExpectedKindPayload(object? payload, string kind) =>
        payload is SupporterAlertPayload p && p.Kind == kind;

    private static bool IsExpectedTipPayload(object? payload) =>
        payload
            is SupporterAlertPayload
            {
                Kind: "tip",
                SupporterDisplayName: "GenerousGoat",
                AmountMinor: 500,
                Currency: "USD",
                MessageText: "keep it up!"
            };
}
