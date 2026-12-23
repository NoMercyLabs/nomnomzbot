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

using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Alerts.Services;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Community.Events;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Widgets.Entities;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// Proves <see cref="FollowBroadcastHandler"/> carries the GAP E3-2 hub-broadcast-layer enrichment
/// (avatar/pronouns/community standing) additively on <see cref="FollowAlertDto"/> — populated when the
/// enricher has data, and <c>null</c> (never a crash) when it doesn't — AND fans the SAME decorated dto to the
/// overlays (generic feed + subscribed widgets) so an OBS overlay never gets a thinner payload than the dashboard.
/// </summary>
public sealed class FollowBroadcastHandlerTests
{
    private static FollowEvent Event(Guid channel) =>
        new()
        {
            BroadcasterId = channel,
            UserId = "u1",
            UserDisplayName = "Stoney",
            UserLogin = "stoney_eagle",
            FollowedAt = DateTimeOffset.UtcNow,
        };

    [Fact]
    public async Task Follow_with_known_viewer_carries_the_enriched_fields()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        enricher
            .EnrichAsync(channel, "u1", Arg.Any<CancellationToken>())
            .Returns(
                new HubUserEnrichment("Stoney", "https://cdn/avatar.png", "they/them", "Subscriber")
            );
        FollowBroadcastHandler handler = new(
            notifier,
            enricher,
            db,
            widgets,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );

        await handler.HandleAsync(Event(channel));

        await notifier
            .Received(1)
            .NotifyChannelAsync(
                channel.ToString(),
                "follow",
                Arg.Is<object>(data =>
                    data is FollowAlertDto
                    && ((FollowAlertDto)data).AvatarUrl == "https://cdn/avatar.png"
                    && ((FollowAlertDto)data).Pronouns == "they/them"
                    && ((FollowAlertDto)data).CommunityStanding == "Subscriber"
                ),
                Arg.Any<CancellationToken>(),
                // The actor rides TOP-LEVEL on the ChannelEvent so the activity feed shows WHO
                // without parsing the per-event data payload.
                userId: "u1",
                userDisplayName: "Stoney",
                source: Arg.Any<IDomainEvent?>()
            );
    }

    [Fact]
    public async Task Follow_with_unknown_viewer_carries_null_enrichment_not_a_crash()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        enricher
            .EnrichAsync(channel, "u1", Arg.Any<CancellationToken>())
            .Returns((HubUserEnrichment?)null);
        FollowBroadcastHandler handler = new(
            notifier,
            enricher,
            db,
            widgets,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );

        await handler.HandleAsync(Event(channel));

        await notifier
            .Received(1)
            .NotifyChannelAsync(
                channel.ToString(),
                "follow",
                Arg.Is<object>(data =>
                    data is FollowAlertDto
                    && ((FollowAlertDto)data).AvatarUrl == null
                    && ((FollowAlertDto)data).Pronouns == null
                    && ((FollowAlertDto)data).CommunityStanding == null
                ),
                Arg.Any<CancellationToken>(),
                userId: Arg.Any<string?>(),
                userDisplayName: Arg.Any<string?>(),
                source: Arg.Any<IDomainEvent?>()
            );
    }

    [Fact]
    public async Task Follow_is_also_pushed_to_overlays_as_a_decorated_follow_event()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        enricher
            .EnrichAsync(channel, "u1", Arg.Any<CancellationToken>())
            .Returns(
                new HubUserEnrichment("Stoney", "https://cdn/avatar.png", "they/them", "Subscriber")
            );
        // A widget that subscribes to "follow" must receive the decorated dto too.
        Widget widget = new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = channel,
            Name = "Follow alert",
            IsEnabled = true,
            EventSubscriptions = ["follow"],
        };
        db.Widgets.Add(widget);
        await db.SaveChangesAsync();

        FollowBroadcastHandler handler = new(
            notifier,
            enricher,
            db,
            widgets,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );

        await handler.HandleAsync(Event(channel));

        // (a) Generic overlay feed — the decorated "follow" event, camelCase JSON carrying the enriched fields.
        await widgets
            .Received(1)
            .BroadcastOverlayEventAsync(
                channel.ToString(),
                Arg.Is<OverlayEventDto>(evt =>
                    evt.Type == "follow"
                    && evt.Payload.Contains("\"avatarUrl\":\"https://cdn/avatar.png\"")
                    && evt.Payload.Contains("\"communityStanding\":\"Subscriber\"")
                ),
                Arg.Any<CancellationToken>()
            );
        // (b) The subscribed widget — the SAME decorated FollowAlertDto, not a thinner payload.
        await widgets
            .Received(1)
            .SendWidgetEventAsync(
                channel.ToString(),
                widget.Id.ToString(),
                Arg.Is<WidgetEventDto>(evt =>
                    evt.EventType == "follow"
                    && evt.Data is FollowAlertDto
                    && ((FollowAlertDto)evt.Data!).AvatarUrl == "https://cdn/avatar.png"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData("Stoney", "Stoney")]
    [InlineData("", "stoney_eagle")]
    public async Task Follow_checks_one_name_for_held_text_the_display_name_else_the_login(
        string displayName,
        string expectedChecked
    )
    {
        IHeldTextService heldText = Substitute.For<IHeldTextService>();
        heldText
            .IsTextHeldAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<DateTimeOffset?>()
            )
            .Returns(false);
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        FollowBroadcastHandler handler = new(
            Substitute.For<IDashboardNotifier>(),
            Substitute.For<IHubUserEnricher>(),
            db,
            Substitute.For<IWidgetNotifier>(),
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>(),
            heldText
        );
        FollowEvent followed = new()
        {
            BroadcasterId = channel,
            UserId = "u1",
            UserDisplayName = displayName,
            UserLogin = "stoney_eagle",
            FollowedAt = DateTimeOffset.UtcNow,
        };

        await handler.HandleAsync(followed);

        await heldText
            .Received(1)
            .IsTextHeldAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<DateTimeOffset?>()
            );
        await heldText
            .Received(1)
            .IsTextHeldAsync(
                channel,
                "u1",
                expectedChecked,
                Arg.Any<CancellationToken>(),
                Arg.Any<DateTimeOffset?>()
            );
    }

    [Fact]
    public async Task Follow_on_the_platform_sentinel_channel_reaches_neither_dashboard_nor_overlays()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        FollowBroadcastHandler handler = new(
            notifier,
            enricher,
            db,
            widgets,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );

        await handler.HandleAsync(Event(Guid.Empty));

        await notifier
            .DidNotReceiveWithAnyArgs()
            .NotifyChannelAsync(default!, default!, default!, default);
        await widgets
            .DidNotReceiveWithAnyArgs()
            .BroadcastOverlayEventAsync(default!, default!, default);
    }
}
