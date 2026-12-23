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
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Alerts.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Stream.Events;
using NomNomzBot.Domain.Widgets.Entities;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// Proves the shoutout broadcasters forward the outgoing/incoming shoutout to dashboard clients over the generic
/// <c>ChannelEvent</c> taxonomy, and that BOTH directions also fan their alert DTO to the overlays — an outgoing
/// <c>!so</c> is just as much an on-stream moment as an incoming one, so a custom alert widget must be able to
/// react to either.
/// </summary>
public sealed class ShoutoutBroadcastHandlersTests
{
    [Fact]
    public async Task ShoutoutSent_MapsRecipient_AsShoutoutSentChannelEvent()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        ShoutoutSentBroadcastHandler handler = new(
            notifier,
            db,
            widgets,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );
        Guid channel = Guid.CreateVersion7();

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                ToUserId = "target-1",
                ToDisplayName = "TargetStreamer",
            }
        );

        await notifier
            .Received(1)
            .NotifyChannelAsync(
                channel.ToString(),
                "shoutout_sent",
                Arg.Is<object>(data =>
                    data is ShoutoutSentAlertDto
                    && ((ShoutoutSentAlertDto)data).ToUserId == "target-1"
                    && ((ShoutoutSentAlertDto)data).ToDisplayName == "TargetStreamer"
                ),
                Arg.Any<CancellationToken>(),
                userId: "target-1",
                userDisplayName: "TargetStreamer",
                source: Arg.Any<IDomainEvent?>()
            );
    }

    [Fact]
    public async Task ShoutoutSent_is_also_pushed_to_overlays_as_a_decorated_event()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        Widget widget = new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = channel,
            Name = "Shoutout alert",
            IsEnabled = true,
            EventSubscriptions = ["shoutout_sent"],
        };
        db.Widgets.Add(widget);
        await db.SaveChangesAsync();

        ShoutoutSentBroadcastHandler handler = new(
            notifier,
            db,
            widgets,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                ToUserId = "target-1",
                ToDisplayName = "TargetStreamer",
            }
        );

        await widgets
            .Received(1)
            .BroadcastOverlayEventAsync(
                channel.ToString(),
                Arg.Is<OverlayEventDto>(evt =>
                    evt.Type == "shoutout_sent"
                    && evt.Payload.Contains("\"toDisplayName\":\"TargetStreamer\"")
                ),
                Arg.Any<CancellationToken>()
            );
        await widgets
            .Received(1)
            .SendWidgetEventAsync(
                channel.ToString(),
                widget.Id.ToString(),
                Arg.Is<WidgetEventDto>(evt =>
                    evt.EventType == "shoutout_sent" && evt.Data is ShoutoutSentAlertDto
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ShoutoutReceived_MapsSourceAndViewerCount_AsShoutoutReceivedChannelEvent()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        ShoutoutReceivedBroadcastHandler handler = new(
            notifier,
            enricher,
            db,
            widgets,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );
        Guid channel = Guid.CreateVersion7();

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                FromBroadcasterId = "source-1",
                FromBroadcasterDisplayName = "SourceStreamer",
                FromBroadcasterLogin = "sourcestreamer",
                ViewerCount = 42,
            }
        );

        await notifier
            .Received(1)
            .NotifyChannelAsync(
                channel.ToString(),
                "shoutout_received",
                Arg.Is<object>(data =>
                    data is ShoutoutReceivedAlertDto
                    && ((ShoutoutReceivedAlertDto)data).FromBroadcasterId == "source-1"
                    && ((ShoutoutReceivedAlertDto)data).FromBroadcasterDisplayName
                        == "SourceStreamer"
                    && ((ShoutoutReceivedAlertDto)data).FromBroadcasterLogin == "sourcestreamer"
                    && ((ShoutoutReceivedAlertDto)data).ViewerCount == 42
                ),
                Arg.Any<CancellationToken>(),
                userId: "source-1",
                userDisplayName: "SourceStreamer",
                source: Arg.Any<IDomainEvent?>()
            );
    }

    [Fact]
    public async Task ShoutoutReceived_WithKnownBroadcaster_CarriesTheEnrichedFields()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        enricher
            .EnrichAsync(channel, "twitch", "source-1", Arg.Any<CancellationToken>())
            .Returns(new HubUserEnrichment("SourceStreamer", "https://cdn/avatar.png", null, null));
        ShoutoutReceivedBroadcastHandler handler = new(
            notifier,
            enricher,
            db,
            widgets,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                FromBroadcasterId = "source-1",
                FromBroadcasterDisplayName = "SourceStreamer",
                FromBroadcasterLogin = "sourcestreamer",
                ViewerCount = 42,
            }
        );

        await notifier
            .Received(1)
            .NotifyChannelAsync(
                channel.ToString(),
                "shoutout_received",
                Arg.Is<object>(data =>
                    data is ShoutoutReceivedAlertDto
                    && ((ShoutoutReceivedAlertDto)data).AvatarUrl == "https://cdn/avatar.png"
                    && ((ShoutoutReceivedAlertDto)data).Pronouns == null
                    && ((ShoutoutReceivedAlertDto)data).CommunityStanding == null
                ),
                Arg.Any<CancellationToken>(),
                userId: "source-1",
                userDisplayName: "SourceStreamer",
                source: Arg.Any<IDomainEvent?>()
            );
    }

    [Fact]
    public async Task ShoutoutReceived_is_also_pushed_to_overlays_as_a_decorated_event()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        enricher
            .EnrichAsync(channel, "twitch", "source-1", Arg.Any<CancellationToken>())
            .Returns(new HubUserEnrichment("SourceStreamer", "https://cdn/avatar.png", null, null));
        Widget widget = new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = channel,
            Name = "Shoutout alert",
            IsEnabled = true,
            EventSubscriptions = ["shoutout_received"],
        };
        db.Widgets.Add(widget);
        await db.SaveChangesAsync();

        ShoutoutReceivedBroadcastHandler handler = new(
            notifier,
            enricher,
            db,
            widgets,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                FromBroadcasterId = "source-1",
                FromBroadcasterDisplayName = "SourceStreamer",
                FromBroadcasterLogin = "sourcestreamer",
                ViewerCount = 42,
            }
        );

        await widgets
            .Received(1)
            .BroadcastOverlayEventAsync(
                channel.ToString(),
                Arg.Is<OverlayEventDto>(evt =>
                    evt.Type == "shoutout_received"
                    && evt.Payload.Contains("\"avatarUrl\":\"https://cdn/avatar.png\"")
                    && evt.Payload.Contains("\"viewerCount\":42")
                ),
                Arg.Any<CancellationToken>()
            );
        await widgets
            .Received(1)
            .SendWidgetEventAsync(
                channel.ToString(),
                widget.Id.ToString(),
                Arg.Is<WidgetEventDto>(evt =>
                    evt.EventType == "shoutout_received" && evt.Data is ShoutoutReceivedAlertDto
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ShoutoutSent_PlatformSentinelChannel_DoesNotNotify()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        ShoutoutSentBroadcastHandler handler = new(
            notifier,
            db,
            widgets,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = Guid.Empty,
                ToUserId = "target-1",
                ToDisplayName = "x",
            }
        );

        await notifier
            .DidNotReceive()
            .NotifyChannelAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<object>(),
                Arg.Any<CancellationToken>(),
                userId: Arg.Any<string?>(),
                userDisplayName: Arg.Any<string?>(),
                source: Arg.Any<IDomainEvent?>()
            );
    }

    /// <summary>
    /// S-REPLAY-SHOUTOUT-CHANNELEVENT's done-when proof: like VIP grants, shoutouts have no sibling
    /// <c>TwitchAlertHandlerBase</c> handler logging the activity-feed row — this broadcast handler IS the
    /// only consumer of <see cref="NomNomzBot.Domain.Stream.Events.ShoutoutSentEvent"/>, so it must write the
    /// <see cref="ChannelEvent"/> itself. Proves a shoutout action produces BOTH a queryable ChannelEvent row
    /// (the same way DashboardController.GetActivity queries them) AND a RenderedAlertCapture correlated to
    /// that same ChannelEvent.Id (not null).
    /// </summary>
    [Fact]
    public async Task ShoutoutSent_LogsChannelEvent_AndCorrelatesTheWidgetCapture_ToItsId()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        Guid eventId = Guid.CreateVersion7();
        db.Widgets.Add(
            new()
            {
                Id = Guid.NewGuid(),
                BroadcasterId = channel,
                Name = "Shoutout alert",
                IsEnabled = true,
                EventSubscriptions = ["shoutout_sent"],
            }
        );
        await db.SaveChangesAsync();

        ShoutoutSentBroadcastHandler handler = new(
            notifier,
            db,
            widgets,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );

        await handler.HandleAsync(
            new()
            {
                EventId = eventId,
                BroadcasterId = channel,
                ToUserId = "target-1",
                ToDisplayName = "TargetStreamer",
            }
        );

        ChannelEvent feedRow = await db.ChannelEvents.SingleAsync(e => e.ChannelId == channel);
        feedRow.Id.Should().Be(eventId.ToString());
        feedRow.Type.Should().Be("channel.shoutout.create");
        feedRow.Data.Should().Contain("\"toUserId\":\"target-1\"");

        RenderedAlertCapture capture = await db.RenderedAlertCaptures.SingleAsync(c =>
            c.BroadcasterId == channel
        );
        capture.ChannelEventId.Should().Be(feedRow.Id);
        capture.ChannelEventId.Should().NotBeNull();
    }

    [Fact]
    public async Task ShoutoutSent_ReDelivery_DoesNotDoubleLogTheChannelEvent()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        Guid eventId = Guid.CreateVersion7();
        ShoutoutSentBroadcastHandler handler = new(
            notifier,
            db,
            widgets,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );
        ShoutoutSentEvent shoutoutSent = new()
        {
            EventId = eventId,
            BroadcasterId = channel,
            ToUserId = "target-1",
            ToDisplayName = "TargetStreamer",
        };

        await handler.HandleAsync(shoutoutSent);
        await handler.HandleAsync(shoutoutSent);

        (await db.ChannelEvents.CountAsync(e => e.ChannelId == channel)).Should().Be(1);
    }

    /// <summary>Mirrors the sent-side proof above for the incoming-shoutout handler.</summary>
    [Fact]
    public async Task ShoutoutReceived_LogsChannelEvent_AndCorrelatesTheWidgetCapture_ToItsId()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        Guid eventId = Guid.CreateVersion7();
        db.Widgets.Add(
            new()
            {
                Id = Guid.NewGuid(),
                BroadcasterId = channel,
                Name = "Shoutout alert",
                IsEnabled = true,
                EventSubscriptions = ["shoutout_received"],
            }
        );
        await db.SaveChangesAsync();

        ShoutoutReceivedBroadcastHandler handler = new(
            notifier,
            enricher,
            db,
            widgets,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );

        await handler.HandleAsync(
            new()
            {
                EventId = eventId,
                BroadcasterId = channel,
                FromBroadcasterId = "source-1",
                FromBroadcasterDisplayName = "SourceStreamer",
                FromBroadcasterLogin = "sourcestreamer",
                ViewerCount = 42,
            }
        );

        ChannelEvent feedRow = await db.ChannelEvents.SingleAsync(e => e.ChannelId == channel);
        feedRow.Id.Should().Be(eventId.ToString());
        feedRow.Type.Should().Be("channel.shoutout.receive");

        RenderedAlertCapture capture = await db.RenderedAlertCaptures.SingleAsync(c =>
            c.BroadcasterId == channel
        );
        capture.ChannelEventId.Should().Be(feedRow.Id);
        capture.ChannelEventId.Should().NotBeNull();
    }
}
