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

using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Overlay;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Application.Platform.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Domain.Widgets.Events;
using NomNomzBot.Infrastructure;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// S-ROTATED-TOKEN-OPEN-PAGE: a page that connected on a widget token the widget no longer accepts must be
/// closed. Proves the consequence — the old-token connection is aborted, the current-token connection stays —
/// at grace end, at once on a second rotation, for a deleted widget, and that the hub records the token a page
/// came in on.
/// </summary>
public sealed class OverlayTokenSweeperTests
{
    private static readonly Guid Broadcaster = Guid.Parse("0192b000-0000-7000-8000-000000000f31");
    private static readonly Guid OtherBroadcaster = Guid.Parse(
        "0192b000-0000-7000-8000-000000000f32"
    );

    private sealed class Rig : IDisposable
    {
        public WidgetTestDbContext Db { get; } = WidgetTestDbContext.New();
        public FakeTimeProvider Clock { get; } = new(new(2026, 10, 4, 12, 0, 0, TimeSpan.Zero));
        public OverlayPresenceRegistry Presence { get; } = new();
        public OverlayTokenSweeper Sweeper { get; }
        private readonly ServiceProvider _provider;

        public Rig()
        {
            ServiceCollection services = new();
            services.AddSingleton<IApplicationDbContext>(Db);
            services.AddSingleton(Presence);
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton<OverlayTokenSweeper>();
            services.AddSingleton(Substitute.For<IDashboardNotifier>());
            services.AddEventHandlersFromAssembly(typeof(OverlayTokenSweeper).Assembly);
            _provider = services.BuildServiceProvider();
            Sweeper = _provider.GetRequiredService<OverlayTokenSweeper>();
        }

        /// <summary>The real "New overlay key" call, over the real event bus and the scanned Api handlers.</summary>
        public async Task RotateChannelKeyAsync()
        {
            Result<string> rotated = await NewChannelService()
                .RotateOverlayTokenAsync(Broadcaster.ToString());

            rotated.IsSuccess.Should().BeTrue(rotated.ErrorMessage);
        }

        /// <summary>The real "Delete channel" call, over the same bus and handlers.</summary>
        public async Task DeleteChannelAsync()
        {
            Result deleted = await NewChannelService().DeleteAsync(Broadcaster.ToString());

            deleted.IsSuccess.Should().BeTrue(deleted.ErrorMessage);
        }

        private ChannelService NewChannelService()
        {
            EventBus bus = new(
                _provider,
                NullLogger<EventBus>.Instance,
                new(NullLogger<EventLogger>.Instance),
                Substitute.For<IChannelOnboardingGate>(),
                Clock,
                new(NullLogger<DetachedWork>.Instance)
            );
            return new(
                Db,
                Clock,
                bus,
                Substitute.For<IChannelRegistry>(),
                Substitute.For<ITwitchEventSubService>(),
                Substitute.For<IChatProvider>(),
                Substitute.For<IBuiltinResponseComposer>(),
                Substitute.For<IBotModeratorStatusService>(),
                Substitute.For<ISupportContactService>(),
                Substitute.For<IDeletedChannelAccessService>(),
                Substitute.For<IDeletedChannelPlanService>(),
                new(DeploymentMode.Saas)
            );
        }

        public async Task<Widget> SeedWidgetAsync(
            string token,
            string? previous = null,
            TimeSpan? previousLeft = null
        )
        {
            Widget widget = new()
            {
                BroadcasterId = Broadcaster,
                Name = "Alerts",
                Framework = "vanilla",
                Source = "custom",
                IsEnabled = true,
                OverlayToken = token,
                PreviousOverlayToken = previous,
                PreviousOverlayTokenExpiresAt = (previous is null) switch
                {
                    true => null,
                    false => Clock.GetUtcNow().Add(previousLeft!.Value).UtcDateTime,
                },
            };
            Db.Widgets.Add(widget);
            await Db.SaveChangesAsync();
            return widget;
        }

        public HubCallerContext Bind(string connectionId, Guid widgetId, string token)
        {
            HubCallerContext context = Substitute.For<HubCallerContext>();
            context.ConnectionId.Returns(connectionId);
            Presence.BindToken(connectionId, Broadcaster, widgetId, token, context);
            return context;
        }

        public async Task<Channel> SeedChannelAsync(Guid channelId, string overlayToken)
        {
            Channel channel = new()
            {
                Id = channelId,
                OwnerUserId = Guid.CreateVersion7(),
                Name = overlayToken,
                NameNormalized = overlayToken,
                OverlayToken = overlayToken,
            };
            Db.Channels.Add(channel);
            await Db.SaveChangesAsync();
            return channel;
        }

        public async Task<OverlayHub> ConnectAsync(string connectionId, OverlayTokenScope scope)
        {
            OverlayTicketService tickets = new(Clock);
            string ticket = tickets.IssueTicket(scope);
            HubCallerContext context = Substitute.For<HubCallerContext>();
            context.ConnectionId.Returns(connectionId);
            DefaultHttpContext http = new();
            http.Request.QueryString = new("?ticket=" + Uri.EscapeDataString(ticket));
            context.GetHttpContext().Returns(http);
            context.Items.Returns(new Dictionary<object, object?>());
            OverlayHub hub = new(
                Db,
                Substitute.For<IWidgetService>(),
                tickets,
                Presence,
                Substitute.For<IChannelRegistry>(),
                Substitute.For<IActionRequiredChangeNotifier>(),
                Substitute.For<IEventBus>(),
                [],
                NullLogger<OverlayHub>.Instance
            )
            {
                Context = context,
                Groups = Substitute.For<IGroupManager>(),
            };
            await hub.OnConnectedAsync();
            return hub;
        }

        public void Dispose()
        {
            _provider.Dispose();
            Db.Dispose();
        }
    }

    [Fact]
    public async Task Old_token_connection_is_aborted_once_the_grace_window_ends_and_the_current_one_stays()
    {
        using Rig rig = new();
        Widget widget = await rig.SeedWidgetAsync("new-tok", "old-tok", TimeSpan.FromMinutes(15));
        HubCallerContext onOld = rig.Bind("conn-old", widget.Id, "old-tok");
        HubCallerContext onNew = rig.Bind("conn-new", widget.Id, "new-tok");

        // Inside the grace window both URLs are still valid: nothing is closed.
        (await rig.Sweeper.SweepAsync(null, CancellationToken.None))
            .Should()
            .Be(0);
        onOld.DidNotReceive().Abort();

        rig.Clock.Advance(TimeSpan.FromMinutes(16));
        int closed = await rig.Sweeper.SweepAsync(null, CancellationToken.None);

        closed.Should().Be(1);
        onOld.Received(1).Abort();
        onNew.DidNotReceive().Abort();
    }

    [Fact]
    public async Task A_second_rotation_aborts_the_oldest_token_at_once_and_keeps_the_grace_token()
    {
        using Rig rig = new();
        Widget widget = await rig.SeedWidgetAsync("mid-tok", "old-tok", TimeSpan.FromMinutes(10));
        HubCallerContext onOld = rig.Bind("conn-old", widget.Id, "old-tok");
        HubCallerContext onMid = rig.Bind("conn-mid", widget.Id, "mid-tok");

        // The second rotation: the live token is retired into the grace slot, the oldest drops out.
        widget.PreviousOverlayToken = "mid-tok";
        widget.PreviousOverlayTokenExpiresAt = rig.Clock.GetUtcNow().AddMinutes(15).UtcDateTime;
        widget.OverlayToken = "newest-tok";
        await rig.Db.SaveChangesAsync();

        int closed = await rig.Sweeper.SweepAsync(Broadcaster, CancellationToken.None);

        closed.Should().Be(1);
        onOld.Received(1).Abort();
        onMid.DidNotReceive().Abort();
    }

    [Fact]
    public async Task A_deleted_widget_has_no_valid_token_so_every_connection_is_aborted()
    {
        using Rig rig = new();
        Widget widget = await rig.SeedWidgetAsync("live-tok");
        HubCallerContext conn = rig.Bind("conn-live", widget.Id, "live-tok");
        widget.DeletedAt = rig.Clock.GetUtcNow().UtcDateTime;
        await rig.Db.SaveChangesAsync();

        (await rig.Sweeper.SweepAsync(Broadcaster, CancellationToken.None)).Should().Be(1);

        conn.Received(1).Abort();
    }

    [Fact]
    public async Task The_rotated_event_handler_sweeps_that_widget_straight_away()
    {
        using Rig rig = new();
        Widget widget = await rig.SeedWidgetAsync("newest-tok");
        HubCallerContext onRetired = rig.Bind("conn-retired", widget.Id, "old-tok");
        HubCallerContext onLive = rig.Bind("conn-live", widget.Id, "newest-tok");

        await new OverlayTokenRotatedHandler(rig.Sweeper).HandleAsync(
            new WidgetOverlayTokenRotatedEvent { BroadcasterId = Broadcaster, WidgetId = widget.Id }
        );

        onRetired.Received(1).Abort();
        onLive.DidNotReceive().Abort();
    }

    /// <summary>"New overlay key" on a channel without widgets: the page on the old channel token closes through
    /// the event, with no timed sweep. A page on the new token, and a page of another channel, stay open.</summary>
    [Fact]
    public async Task A_new_key_closes_the_channel_page_at_once_when_the_channel_has_no_widgets()
    {
        using Rig rig = new();
        Channel channel = await rig.SeedChannelAsync(Broadcaster, "old-channel-tok");
        await rig.SeedChannelAsync(OtherBroadcaster, "other-channel-tok");
        OverlayHub onOld = await rig.ConnectAsync(
            "conn-old",
            new(Broadcaster, null, "old-channel-tok")
        );
        OverlayHub onOther = await rig.ConnectAsync(
            "conn-other",
            new(OtherBroadcaster, null, "other-channel-tok")
        );

        await rig.RotateChannelKeyAsync();

        onOld.Context.Received(1).Abort();
        onOther.Context.DidNotReceive().Abort();

        await onOld.OnDisconnectedAsync(null);
        await rig.ConnectAsync("conn-new", new(Broadcaster, null, channel.OverlayToken));
        (await rig.Sweeper.SweepAsync(null, CancellationToken.None))
            .Should()
            .Be(0, "the new channel token is accepted");
    }

    /// <summary>One sweep closes every page of the channel: each is aborted exactly once, however many widgets
    /// the channel has.</summary>
    [Fact]
    public async Task A_new_key_closes_every_widget_page_of_the_channel_once()
    {
        using Rig rig = new();
        await rig.SeedChannelAsync(Broadcaster, "old-channel-tok");
        Widget alerts = await rig.SeedWidgetAsync("alerts-tok");
        Widget chat = await rig.SeedWidgetAsync("chat-tok", "chat-old", TimeSpan.FromMinutes(10));
        HubCallerContext onAlerts = rig.Bind("conn-alerts", alerts.Id, "alerts-tok");
        HubCallerContext onChat = rig.Bind("conn-chat", chat.Id, "chat-tok");
        HubCallerContext onChatGrace = rig.Bind("conn-grace", chat.Id, "chat-old");
        OverlayHub onChannel = await rig.ConnectAsync(
            "conn-channel",
            new(Broadcaster, null, "old-channel-tok")
        );
        rig.Presence.IsWidgetAttached(Broadcaster, alerts.Id)
            .Should()
            .BeFalse("a channel-token page is not an open widget");

        await rig.RotateChannelKeyAsync();

        onAlerts.Received(1).Abort();
        onChat.Received(1).Abort();
        onChatGrace.Received(1).Abort();
        onChannel.Context.Received(1).Abort();
    }

    /// <summary>Deleting a channel closes its open pages through the event, with no timed sweep.</summary>
    [Fact]
    public async Task Deleting_the_channel_closes_its_widget_page_and_its_channel_page_at_once()
    {
        using Rig rig = new();
        await rig.SeedChannelAsync(Broadcaster, "channel-tok");
        await rig.SeedChannelAsync(OtherBroadcaster, "other-channel-tok");
        Widget alerts = await rig.SeedWidgetAsync("alerts-tok");
        HubCallerContext onAlerts = rig.Bind("conn-alerts", alerts.Id, "alerts-tok");
        OverlayHub onChannel = await rig.ConnectAsync(
            "conn-channel",
            new(Broadcaster, null, "channel-tok")
        );
        OverlayHub onOther = await rig.ConnectAsync(
            "conn-other",
            new(OtherBroadcaster, null, "other-channel-tok")
        );

        await rig.DeleteChannelAsync();

        onAlerts.Received(1).Abort();
        onChannel.Context.Received(1).Abort();
        onOther.Context.DidNotReceive().Abort();
    }

    /// <summary>A page that slipped past the event is closed by the next timed sweep.</summary>
    [Fact]
    public async Task The_timed_sweep_closes_a_widget_page_of_a_deleted_channel()
    {
        using Rig rig = new();
        Channel channel = await rig.SeedChannelAsync(Broadcaster, "channel-tok");
        Widget alerts = await rig.SeedWidgetAsync("alerts-tok");
        HubCallerContext onAlerts = rig.Bind("conn-alerts", alerts.Id, "alerts-tok");
        channel.DeletedAt = rig.Clock.GetUtcNow().UtcDateTime;
        await rig.Db.SaveChangesAsync();

        (await rig.Sweeper.SweepAsync(null, CancellationToken.None)).Should().Be(1);

        onAlerts.Received(1).Abort();
    }

    /// <summary>The timed sweep checks every channel, so a valid channel-token page must survive it.</summary>
    [Fact]
    public async Task The_timed_sweep_closes_only_the_page_whose_channel_token_was_replaced()
    {
        using Rig rig = new();
        Channel channel = await rig.SeedChannelAsync(Broadcaster, "old-channel-tok");
        await rig.SeedChannelAsync(OtherBroadcaster, "other-channel-tok");
        OverlayHub onOld = await rig.ConnectAsync(
            "conn-old",
            new(Broadcaster, null, "old-channel-tok")
        );
        OverlayHub onOther = await rig.ConnectAsync(
            "conn-other",
            new(OtherBroadcaster, null, "other-channel-tok")
        );
        channel.OverlayToken = "new-channel-tok";
        await rig.Db.SaveChangesAsync();

        int closed = await rig.Sweeper.SweepAsync(null, CancellationToken.None);

        closed.Should().Be(1);
        onOld.Context.Received(1).Abort();
        onOther.Context.DidNotReceive().Abort();
    }

    [Fact]
    public async Task Hub_connect_binds_the_widget_token_and_disconnect_forgets_it()
    {
        using Rig rig = new();
        Guid widgetId = Guid.CreateVersion7();

        OverlayHub hub = await rig.ConnectAsync("conn-1", new(Broadcaster, widgetId, "old-tok"));

        OverlayPresenceRegistry.BoundConnection bound = rig
            .Presence.BoundConnections(Broadcaster)
            .Should()
            .ContainSingle()
            .Subject;
        bound.ConnectionId.Should().Be("conn-1");
        bound.Token.Should().Be("old-tok");

        await hub.OnDisconnectedAsync(null);

        rig.Presence.BoundConnections(Broadcaster).Should().BeEmpty();
    }
}
