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
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Alerts.Services;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Widgets.Entities;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// Proves the sub / resub / gift / cheer / raid broadcasters push their alert DTO to the dashboard AND fan the SAME
/// dto to the overlays (generic feed + subscribed widgets) — replacing the deleted minimal <c>new { user, ... }</c>
/// widget handlers, so an OBS overlay now receives the same typed alert shape the dashboard consumes rather than a
/// thin anonymous payload.
/// </summary>
public sealed class SubscriptionCheerRaidBroadcastTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cheer_and_resub_alerts_exclude_held_text_from_dashboard_and_overlays(
        bool held
    )
    {
        (IDashboardNotifier notifier, IWidgetNotifier widgets, WidgetTestDbContext db) = Build();
        await using WidgetTestDbContext _ = db;
        Guid channel = Guid.CreateVersion7();
        IHeldTextService heldText = Substitute.For<IHeldTextService>();
        heldText
            .IsTextHeldAsync(
                channel,
                "u1",
                "viewer words",
                Arg.Any<CancellationToken>(),
                Arg.Any<DateTimeOffset?>()
            )
            .Returns(held);
        CheerBroadcastHandler cheer = new(
            notifier,
            db,
            widgets,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>(),
            heldText
        );
        ResubscriptionBroadcastHandler resub = new(
            notifier,
            db,
            widgets,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>(),
            heldText
        );

        await cheer.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                UserId = "u1",
                UserDisplayName = "Viewer",
                Bits = 100,
                Message = "viewer words",
                IsAnonymous = false,
            }
        );
        await resub.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                UserId = "u1",
                UserDisplayName = "Viewer",
                Tier = "1000",
                CumulativeMonths = 2,
                StreakMonths = 2,
                Message = "viewer words",
            }
        );

        await notifier
            .Received(1)
            .NotifyChannelAsync(
                channel.ToString(),
                "cheer",
                Arg.Is<object>(data =>
                    data is CheerAlertDto
                    && ((CheerAlertDto)data).Message == (held ? "" : "viewer words")
                ),
                Arg.Any<CancellationToken>(),
                userId: "u1",
                userDisplayName: "Viewer",
                source: Arg.Any<IDomainEvent?>()
            );
        await notifier
            .Received(1)
            .NotifyChannelAsync(
                channel.ToString(),
                "resub",
                Arg.Is<object>(data =>
                    data is ResubAlertDto
                    && ((ResubAlertDto)data).Message == (held ? null : "viewer words")
                ),
                Arg.Any<CancellationToken>(),
                userId: "u1",
                userDisplayName: "Viewer",
                source: Arg.Any<IDomainEvent?>()
            );
        await widgets
            .Received(2)
            .BroadcastOverlayEventAsync(
                channel.ToString(),
                Arg.Is<OverlayEventDto>(overlay =>
                    held
                        ? !overlay.Payload.Contains("viewer words")
                        : overlay.Payload.Contains("viewer words")
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Follow_alert_with_a_held_name_skips_the_overlay_and_hides_the_name(bool held)
    {
        (IDashboardNotifier notifier, IWidgetNotifier widgets, WidgetTestDbContext db) = Build();
        await using WidgetTestDbContext _ = db;
        Guid channel = Guid.CreateVersion7();
        IHeldTextService heldText = Substitute.For<IHeldTextService>();
        heldText
            .IsTextHeldAsync(
                channel,
                "u1",
                "BadName",
                Arg.Any<CancellationToken>(),
                Arg.Any<DateTimeOffset?>()
            )
            .Returns(held);
        FollowBroadcastHandler handler = new(
            notifier,
            Substitute.For<IHubUserEnricher>(),
            db,
            widgets,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>(),
            heldText
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                UserId = "u1",
                UserDisplayName = "BadName",
                UserLogin = "badname",
                FollowedAt = DateTimeOffset.UtcNow,
            }
        );

        await notifier
            .Received(1)
            .NotifyChannelAsync(
                channel.ToString(),
                "follow",
                Arg.Is<object>(data =>
                    data is FollowAlertDto
                    && (((FollowAlertDto)data).DisplayName == "BadName") == !held
                ),
                Arg.Any<CancellationToken>(),
                userId: "u1",
                userDisplayName: Arg.Is<string?>(name => (name == "BadName") == !held),
                source: Arg.Any<IDomainEvent?>()
            );
        await widgets
            .Received(held ? 0 : 1)
            .BroadcastOverlayEventAsync(
                channel.ToString(),
                Arg.Any<OverlayEventDto>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Raid_alert_with_a_held_name_skips_the_overlay_and_shows_a_neutral_label(
        bool held
    )
    {
        (IDashboardNotifier notifier, IWidgetNotifier widgets, WidgetTestDbContext db) = Build();
        await using WidgetTestDbContext _ = db;
        Guid channel = Guid.CreateVersion7();
        IHeldTextService heldText = Substitute.For<IHeldTextService>();
        heldText
            .IsTextHeldAsync(
                channel,
                "r1",
                "BadRaider",
                Arg.Any<CancellationToken>(),
                Arg.Any<DateTimeOffset?>()
            )
            .Returns(held);
        RaidBroadcastHandler handler = new(
            notifier,
            db,
            widgets,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>(),
            heldText
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                FromUserId = "r1",
                FromDisplayName = "BadRaider",
                FromLogin = "badraider",
                ViewerCount = 42,
            }
        );

        await notifier
            .Received(1)
            .NotifyChannelAsync(
                channel.ToString(),
                "raid",
                Arg.Is<object>(data =>
                    data is RaidAlertDto
                    && (((RaidAlertDto)data).FromDisplayName == "BadRaider") == !held
                    && ((RaidAlertDto)data).FromLogin == (held ? "" : "badraider")
                    && ((RaidAlertDto)data).ViewerCount == 42
                ),
                Arg.Any<CancellationToken>(),
                userId: "r1",
                userDisplayName: Arg.Is<string?>(name => (name == "BadRaider") == !held),
                source: Arg.Any<IDomainEvent?>()
            );
        await widgets
            .Received(held ? 0 : 1)
            .BroadcastOverlayEventAsync(
                channel.ToString(),
                Arg.Any<OverlayEventDto>(),
                Arg.Any<CancellationToken>()
            );
    }

    private static (
        IDashboardNotifier Notifier,
        IWidgetNotifier Widgets,
        WidgetTestDbContext Db
    ) Build() =>
        (
            Substitute.For<IDashboardNotifier>(),
            Substitute.For<IWidgetNotifier>(),
            WidgetTestDbContext.New()
        );

    [Fact]
    public async Task Each_viewer_alert_from_Kick_names_Kick_on_the_overlay()
    {
        (IDashboardNotifier notifier, IWidgetNotifier widgets, WidgetTestDbContext db) = Build();
        await using WidgetTestDbContext _ = db;
        IAlertQueueService queue = Substitute.For<IAlertQueueService>();
        IWidgetService service = Substitute.For<IWidgetService>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        Guid channel = Guid.CreateVersion7();

        await new FollowBroadcastHandler(
            notifier,
            enricher,
            db,
            widgets,
            queue,
            service
        ).HandleAsync(
            new()
            {
                BroadcasterId = channel,
                Provider = "kick",
                UserId = "222",
                UserDisplayName = "Viewer",
                UserLogin = "viewer",
                FollowedAt = DateTimeOffset.UtcNow,
            }
        );
        await new NewSubscriptionBroadcastHandler(
            notifier,
            db,
            widgets,
            queue,
            service
        ).HandleAsync(
            new()
            {
                BroadcasterId = channel,
                Provider = "kick",
                UserId = "222",
                UserDisplayName = "Viewer",
                Tier = "1000",
            }
        );
        await new ResubscriptionBroadcastHandler(notifier, db, widgets, queue, service).HandleAsync(
            new()
            {
                BroadcasterId = channel,
                Provider = "kick",
                UserId = "222",
                UserDisplayName = "Viewer",
                Tier = "1000",
                CumulativeMonths = 2,
                StreakMonths = 2,
            }
        );
        await new GiftSubscriptionBroadcastHandler(
            notifier,
            db,
            widgets,
            queue,
            service
        ).HandleAsync(
            new()
            {
                BroadcasterId = channel,
                Provider = "kick",
                GifterUserId = "222",
                GifterDisplayName = "Viewer",
                Tier = "1000",
                GiftCount = 1,
                IsAnonymous = false,
                Recipients = [],
            }
        );
        await new CheerBroadcastHandler(notifier, db, widgets, queue, service).HandleAsync(
            new()
            {
                BroadcasterId = channel,
                Provider = "kick",
                UserId = "222",
                UserDisplayName = "Viewer",
                Bits = 100,
                Message = string.Empty,
                IsAnonymous = false,
            }
        );

        foreach (string alert in new[] { "follow", "subscription", "resub", "gift", "cheer" })
            await widgets
                .Received(1)
                .BroadcastOverlayEventAsync(
                    channel.ToString(),
                    Arg.Is<OverlayEventDto>(overlay =>
                        overlay.Type == alert && overlay.Payload.Contains("\"provider\":\"kick\"")
                    ),
                    Arg.Any<CancellationToken>()
                );
    }

    [Fact]
    public async Task NewSubscription_reaches_the_dashboard_and_the_overlay_feed()
    {
        (IDashboardNotifier notifier, IWidgetNotifier widgets, WidgetTestDbContext db) = Build();
        await using WidgetTestDbContext _ = db;
        Guid channel = Guid.CreateVersion7();
        NewSubscriptionBroadcastHandler handler = new(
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
                UserId = "u1",
                UserDisplayName = "Subber",
                Tier = "1000",
            }
        );

        await notifier
            .Received(1)
            .NotifyChannelAsync(
                channel.ToString(),
                "subscription",
                Arg.Is<object>(data =>
                    data is SubscriptionAlertDto
                    && ((SubscriptionAlertDto)data).DisplayName == "Subber"
                    && ((SubscriptionAlertDto)data).Tier == "1000"
                ),
                Arg.Any<CancellationToken>(),
                userId: "u1",
                userDisplayName: "Subber",
                source: Arg.Any<IDomainEvent?>()
            );
        await widgets
            .Received(1)
            .BroadcastOverlayEventAsync(
                channel.ToString(),
                Arg.Is<OverlayEventDto>(evt =>
                    evt.Type == "subscription"
                    && evt.Payload.Contains("\"displayName\":\"Subber\"")
                    && evt.Payload.Contains("\"tier\":\"1000\"")
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_gifted_recipient_is_not_broadcast_as_a_self_subscription()
    {
        (IDashboardNotifier notifier, IWidgetNotifier widgets, WidgetTestDbContext db) = Build();
        await using WidgetTestDbContext _ = db;
        NewSubscriptionBroadcastHandler handler = new(
            notifier,
            db,
            widgets,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = Guid.CreateVersion7(),
                UserId = "u1",
                UserDisplayName = "Lucky",
                Tier = "1000",
                IsGift = true,
            }
        );

        Assert.Empty(notifier.ReceivedCalls());
        Assert.Empty(widgets.ReceivedCalls());
    }

    [Fact]
    public async Task NewSubscription_reaches_a_subscribed_widget_with_the_typed_dto()
    {
        (IDashboardNotifier notifier, IWidgetNotifier widgets, WidgetTestDbContext db) = Build();
        await using WidgetTestDbContext _ = db;
        Guid channel = Guid.CreateVersion7();
        Widget widget = new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = channel,
            Name = "Sub alert",
            IsEnabled = true,
            EventSubscriptions = ["subscription"],
        };
        db.Widgets.Add(widget);
        await db.SaveChangesAsync();
        NewSubscriptionBroadcastHandler handler = new(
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
                UserId = "u1",
                UserDisplayName = "Subber",
                Tier = "2000",
            }
        );

        await widgets
            .Received(1)
            .SendWidgetEventAsync(
                channel.ToString(),
                widget.Id.ToString(),
                Arg.Is<WidgetEventDto>(evt =>
                    evt.EventType == "subscription"
                    && evt.Data is SubscriptionAlertDto
                    && ((SubscriptionAlertDto)evt.Data!).Tier == "2000"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Resubscription_reaches_the_dashboard_and_the_overlay_feed()
    {
        (IDashboardNotifier notifier, IWidgetNotifier widgets, WidgetTestDbContext db) = Build();
        await using WidgetTestDbContext _ = db;
        Guid channel = Guid.CreateVersion7();
        ResubscriptionBroadcastHandler handler = new(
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
                UserId = "u1",
                UserDisplayName = "Loyal",
                Tier = "1000",
                CumulativeMonths = 6,
                StreakMonths = 3,
                Message = "still here",
            }
        );

        await notifier
            .Received(1)
            .NotifyChannelAsync(
                channel.ToString(),
                "resub",
                Arg.Is<object>(data =>
                    data is ResubAlertDto
                    && ((ResubAlertDto)data).Months == 6
                    && ((ResubAlertDto)data).Streak == 3
                ),
                Arg.Any<CancellationToken>(),
                userId: "u1",
                userDisplayName: "Loyal",
                source: Arg.Any<IDomainEvent?>()
            );
        await widgets
            .Received(1)
            .BroadcastOverlayEventAsync(
                channel.ToString(),
                Arg.Is<OverlayEventDto>(evt =>
                    evt.Type == "resub"
                    && evt.Payload.Contains("\"months\":6")
                    && evt.Payload.Contains("\"streak\":3")
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task GiftSubscription_reaches_the_dashboard_and_the_overlay_feed()
    {
        (IDashboardNotifier notifier, IWidgetNotifier widgets, WidgetTestDbContext db) = Build();
        await using WidgetTestDbContext _ = db;
        Guid channel = Guid.CreateVersion7();
        GiftSubscriptionBroadcastHandler handler = new(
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
                GifterUserId = "g1",
                GifterDisplayName = "Generous",
                Tier = "1000",
                GiftCount = 5,
                IsAnonymous = false,
                Recipients = [new("r1", "Lucky")],
            }
        );

        await notifier
            .Received(1)
            .NotifyChannelAsync(
                channel.ToString(),
                "gift",
                Arg.Is<object>(data =>
                    data is GiftSubAlertDto
                    && ((GiftSubAlertDto)data).GifterDisplayName == "Generous"
                    && ((GiftSubAlertDto)data).Count == 5
                    && !((GiftSubAlertDto)data).Anonymous
                ),
                Arg.Any<CancellationToken>(),
                userId: "g1",
                userDisplayName: "Generous",
                source: Arg.Any<IDomainEvent?>()
            );
        await widgets
            .Received(1)
            .BroadcastOverlayEventAsync(
                channel.ToString(),
                Arg.Is<OverlayEventDto>(evt =>
                    evt.Type == "gift"
                    && evt.Payload.Contains("\"gifterDisplayName\":\"Generous\"")
                    && evt.Payload.Contains("\"count\":5")
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task GiftSubscription_reaches_a_widget_subscribed_to_gift()
    {
        // "gift" — NOT "gift_sub" — is the canonical event name: it is what the first-party SFCs
        // (alerts/goal_bar/labels/event_ticker) bind and what the seeder's DefaultEventSubscriptions carry.
        (IDashboardNotifier notifier, IWidgetNotifier widgets, WidgetTestDbContext db) = Build();
        await using WidgetTestDbContext _ = db;
        Guid channel = Guid.CreateVersion7();
        Widget widget = new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = channel,
            Name = "Alerts",
            IsEnabled = true,
            EventSubscriptions = ["gift"],
        };
        db.Widgets.Add(widget);
        await db.SaveChangesAsync();
        GiftSubscriptionBroadcastHandler handler = new(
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
                GifterUserId = "g1",
                GifterDisplayName = "Generous",
                Tier = "1000",
                GiftCount = 5,
                IsAnonymous = false,
                Recipients = [new("r1", "Lucky")],
            }
        );

        await widgets
            .Received(1)
            .SendWidgetEventAsync(
                channel.ToString(),
                widget.Id.ToString(),
                Arg.Is<WidgetEventDto>(evt =>
                    evt.EventType == "gift"
                    && evt.Data is GiftSubAlertDto
                    && ((GiftSubAlertDto)evt.Data!).Count == 5
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Cheer_reaches_the_dashboard_and_the_overlay_feed()
    {
        (IDashboardNotifier notifier, IWidgetNotifier widgets, WidgetTestDbContext db) = Build();
        await using WidgetTestDbContext _ = db;
        Guid channel = Guid.CreateVersion7();
        CheerBroadcastHandler handler = new(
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
                UserId = "u1",
                UserDisplayName = "Cheerer",
                Bits = 100,
                Message = "pog",
                IsAnonymous = false,
            }
        );

        await notifier
            .Received(1)
            .NotifyChannelAsync(
                channel.ToString(),
                "cheer",
                Arg.Is<object>(data =>
                    data is CheerAlertDto
                    && ((CheerAlertDto)data).Bits == 100
                    && ((CheerAlertDto)data).DisplayName == "Cheerer"
                ),
                Arg.Any<CancellationToken>(),
                userId: "u1",
                userDisplayName: "Cheerer",
                source: Arg.Any<IDomainEvent?>()
            );
        await widgets
            .Received(1)
            .BroadcastOverlayEventAsync(
                channel.ToString(),
                Arg.Is<OverlayEventDto>(evt =>
                    evt.Type == "cheer"
                    && evt.Payload.Contains("\"bits\":100")
                    && evt.Payload.Contains("\"displayName\":\"Cheerer\"")
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData("youtube", 550, "$5.50")]
    [InlineData("kick", 100, null)]
    [InlineData("twitch", 100, null)]
    public async Task Only_a_Super_Chat_carries_a_price_to_the_dashboard_and_the_overlays(
        string provider,
        int amount,
        string? price
    )
    {
        (IDashboardNotifier notifier, IWidgetNotifier widgets, WidgetTestDbContext db) = Build();
        await using WidgetTestDbContext _ = db;
        List<object?> dashboard = [];
        List<string> overlays = [];
        await notifier.NotifyChannelAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Do<object>(dashboard.Add),
            Arg.Any<CancellationToken>(),
            userId: Arg.Any<string?>(),
            userDisplayName: Arg.Any<string?>(),
            source: Arg.Any<IDomainEvent?>()
        );
        await widgets.BroadcastOverlayEventAsync(
            Arg.Any<string>(),
            Arg.Do<OverlayEventDto>(overlay => overlays.Add(overlay.Payload)),
            Arg.Any<CancellationToken>()
        );
        CheerBroadcastHandler handler = new(
            notifier,
            db,
            widgets,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = Guid.CreateVersion7(),
                Provider = provider,
                UserId = "u1",
                UserDisplayName = "Supporter",
                Bits = amount,
                Message = string.Empty,
                IsAnonymous = false,
                AmountDisplay = price,
            }
        );

        CheerAlertDto alert = Assert.IsType<CheerAlertDto>(Assert.Single(dashboard));
        Assert.Equal((amount, price), (alert.Bits, alert.AmountDisplay));

        using JsonDocument overlay = JsonDocument.Parse(Assert.Single(overlays));
        JsonElement payload = overlay.RootElement;
        string? overlayPrice = payload.TryGetProperty(
            "amountDisplay",
            out JsonElement display
        ) switch
        {
            true => display.GetString(),
            false => null,
        };
        Assert.Equal(price, overlayPrice);
        Assert.Equal(amount, payload.GetProperty("bits").GetInt32());
        Assert.Equal(provider, payload.GetProperty("provider").GetString());
    }

    [Fact]
    public async Task Cheer_with_a_sticker_image_url_carries_it_through_to_the_dashboard_dto()
    {
        // S-YT-STICKER-IMAGE — a YouTube Super Sticker's resolved image survives CheerEvent → CheerAlertDto.
        (IDashboardNotifier notifier, IWidgetNotifier widgets, WidgetTestDbContext db) = Build();
        await using WidgetTestDbContext _ = db;
        Guid channel = Guid.CreateVersion7();
        CheerBroadcastHandler handler = new(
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
                Provider = "youtube",
                UserId = "u1",
                UserDisplayName = "Sticker Fan",
                Bits = 200,
                Message = ":heart:",
                IsAnonymous = false,
                ImageUrl = "https://lh3.googleusercontent.com/sticker-42.png",
            }
        );

        await notifier
            .Received(1)
            .NotifyChannelAsync(
                channel.ToString(),
                "cheer",
                Arg.Is<object>(data =>
                    data is CheerAlertDto
                    && ((CheerAlertDto)data).ImageUrl
                        == "https://lh3.googleusercontent.com/sticker-42.png"
                ),
                Arg.Any<CancellationToken>(),
                userId: "u1",
                userDisplayName: "Sticker Fan",
                source: Arg.Any<IDomainEvent?>()
            );
    }

    [Fact]
    public async Task Cheer_with_no_image_url_carries_a_null_image_through_no_regression()
    {
        // A Twitch/Kick cheer never sets ImageUrl — proves the new field does not break the existing shape.
        (IDashboardNotifier notifier, IWidgetNotifier widgets, WidgetTestDbContext db) = Build();
        await using WidgetTestDbContext _ = db;
        Guid channel = Guid.CreateVersion7();
        CheerBroadcastHandler handler = new(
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
                UserId = "u1",
                UserDisplayName = "Cheerer",
                Bits = 100,
                Message = "pog",
                IsAnonymous = false,
            }
        );

        await notifier
            .Received(1)
            .NotifyChannelAsync(
                channel.ToString(),
                "cheer",
                Arg.Is<object>(data =>
                    data is CheerAlertDto && ((CheerAlertDto)data).ImageUrl == null
                ),
                Arg.Any<CancellationToken>(),
                userId: "u1",
                userDisplayName: "Cheerer",
                source: Arg.Any<IDomainEvent?>()
            );
    }

    [Fact]
    public async Task Raid_reaches_the_dashboard_and_the_overlay_feed()
    {
        (IDashboardNotifier notifier, IWidgetNotifier widgets, WidgetTestDbContext db) = Build();
        await using WidgetTestDbContext _ = db;
        Guid channel = Guid.CreateVersion7();
        RaidBroadcastHandler handler = new(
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
                FromUserId = "u1",
                FromDisplayName = "Raider",
                FromLogin = "raider",
                ViewerCount = 50,
            }
        );

        await notifier
            .Received(1)
            .NotifyChannelAsync(
                channel.ToString(),
                "raid",
                Arg.Is<object>(data =>
                    data is RaidAlertDto
                    && ((RaidAlertDto)data).FromDisplayName == "Raider"
                    && ((RaidAlertDto)data).ViewerCount == 50
                ),
                Arg.Any<CancellationToken>(),
                userId: "u1",
                userDisplayName: "Raider",
                source: Arg.Any<IDomainEvent?>()
            );
        await widgets
            .Received(1)
            .BroadcastOverlayEventAsync(
                channel.ToString(),
                Arg.Is<OverlayEventDto>(evt =>
                    evt.Type == "raid"
                    && evt.Payload.Contains("\"fromDisplayName\":\"Raider\"")
                    && evt.Payload.Contains("\"viewerCount\":50")
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Cheer_on_the_platform_sentinel_channel_reaches_neither_surface()
    {
        (IDashboardNotifier notifier, IWidgetNotifier widgets, WidgetTestDbContext db) = Build();
        await using WidgetTestDbContext _ = db;
        CheerBroadcastHandler handler = new(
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
                UserId = "u1",
                UserDisplayName = "Cheerer",
                Bits = 100,
                Message = "pog",
                IsAnonymous = false,
            }
        );

        await notifier.DidNotReceiveWithAnyArgs().NotifyChannelAsync(default!, default!, default!);
        await widgets.DidNotReceiveWithAnyArgs().BroadcastOverlayEventAsync(default!, default!);
    }
}
