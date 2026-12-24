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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Alerts.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Alerts.Entities;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Alerts.Services;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Content.Widgets;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform;
using NomNomzBot.Infrastructure.Tests.Widgets;
using NomNomzBot.Infrastructure.Widgets;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Alerts;

/// <summary>
/// S059 (widgets-overlays.md §1.2): "the ONE alert queue across every platform connection" — proves the queue
/// exists independently of the widget gallery (Done-when 1), is genuinely cross-platform (Done-when 2), and
/// never claims delivery it did not achieve (Done-when 3, the overlay-only-output presence-check law TTS and
/// the widget test-button both paid to learn). <see cref="AlertQueueService"/> is exercised against a REAL
/// SQLite-backed <see cref="IApplicationDbContext"/> and a REAL <see cref="WidgetService"/> (so
/// <c>EnsureSystemWidgetAsync</c>'s get-or-create genuinely runs), with only the overlay-presence and
/// notifier seams substituted.
/// </summary>
public sealed class AlertQueueServiceTests
{
    private static readonly FakeTimeProvider Clock = new(new(2026, 9, 6, 12, 0, 0, TimeSpan.Zero));
    private static readonly IConfiguration EmptyConfig = new ConfigurationBuilder().Build();
    private static readonly ILockdownService NoLockdown = Substitute.For<ILockdownService>();

    private static WidgetService NewWidgetService(
        IApplicationDbContext db,
        IOverlayPresenceRegistry presence
    )
    {
        IWidgetBuildService build = Substitute.For<IWidgetBuildService>();
        build
            .BuildAsync(Arg.Any<WidgetBuildInput>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(new WidgetBuildOutput("BUNDLE", "hash", "")));
        return new(
            db,
            EmptyConfig,
            Substitute.For<IEventBus>(),
            build,
            new WidgetSettingsSchemaProvider(),
            Clock,
            Substitute.For<IMusicService>(),
            Substitute.For<IScriptStorageService>(),
            new PipelineStepReferenceScanner(db),
            presence,
            Substitute.For<IPlaybackStateReader>()
        );
    }

    private static async Task SeedChannelAsync(WidgetSqliteTestDatabase database, Guid channelId)
    {
        await using WidgetTestDbContext db = database.NewContext();
        db.Channels.Add(
            new()
            {
                Id = channelId,
                OwnerUserId = Guid.CreateVersion7(),
                TwitchChannelId = channelId.ToString("N")[..12],
                Name = "teststreamer",
                NameNormalized = "teststreamer",
                OverlayToken = channelId.ToString("N"),
            }
        );
        await db.SaveChangesAsync();
    }

    private static async Task SeedAlertsGalleryItemAsync(WidgetSqliteTestDatabase database)
    {
        await using WidgetTestDbContext db = database.NewContext();
        db.WidgetGalleryItems.Add(AlertsGalleryItem());
        await db.SaveChangesAsync();
    }

    private static WidgetGalleryItem AlertsGalleryItem() =>
        new()
        {
            Id = Guid.CreateVersion7(),
            Name = "Alerts",
            Description = "System alert surface",
            Framework = "vue",
            TrustTier = "first_party",
            SourceKind = "in_repo",
            NaturalKey = "alerts",
            SourceCode = "ALERTS_SOURCE",
            ReviewStatus = "verified",
            AvailableInSaaS = true,
            DefaultEventSubscriptions = ["follow", "supporter.tip", "supporter.merch"],
            DefaultSettings = new() { ["durationMs"] = 6000 },
        };

    private static AlertQueueService NewQueue(
        IApplicationDbContext db,
        IOverlayPresenceRegistry presence
    ) =>
        new(
            db,
            NewWidgetService(db, presence),
            presence,
            Substitute.For<IWidgetEventNotifier>(),
            Clock,
            NoLockdown
        );

    [Fact]
    public async Task A_youtube_request_lists_its_super_chat_and_sees_the_twitch_overlay_connected()
    {
        using LinkedChannelsDatabase database = new();
        FakePresenceRegistry presence = new();
        await using (AppDbContext db = database.NewContext())
        {
            db.WidgetGalleryItems.Add(AlertsGalleryItem());
            await db.SaveChangesAsync();
            await NewQueue(db, presence)
                .EnqueueAsync(
                    LinkedChannelsDatabase.YouTube,
                    "youtube",
                    "supporter.tip",
                    new { user = "Viewer" }
                );
        }

        presence.Attached = true;
        await using AppDbContext request = database.NewRequestContext(
            LinkedChannelsDatabase.YouTube
        );
        Result<AlertQueueDto> queue = await NewQueue(request, presence)
            .GetQueueAsync(LinkedChannelsDatabase.YouTube);

        AlertQueueEntryDto entry = queue.Value.Entries.Should().ContainSingle().Subject;
        entry.Provider.Should().Be("youtube");
        entry.Kind.Should().Be("supporter.tip");
        queue.Value.OverlayConnected.Should().BeTrue();
        // Reading the queue installs no second alerts widget on either channel.
        await using AppDbContext verify = database.NewContext();
        Widget surface = await verify.Widgets.SingleAsync();
        surface.BroadcasterId.Should().Be(LinkedChannelsDatabase.Twitch);
    }

    [Fact]
    public async Task A_youtube_request_with_no_alerts_widget_on_twitch_installs_none()
    {
        using LinkedChannelsDatabase database = new();
        await using AppDbContext request = database.NewRequestContext(
            LinkedChannelsDatabase.YouTube
        );
        request.WidgetGalleryItems.Add(AlertsGalleryItem());
        await request.SaveChangesAsync();

        Result<AlertQueueDto> queue = await NewQueue(
                request,
                new FakePresenceRegistry { Attached = true }
            )
            .GetQueueAsync(LinkedChannelsDatabase.YouTube);

        queue.Value.OverlayConnected.Should().BeFalse();
        await using AppDbContext verify = database.NewContext();
        (await verify.Widgets.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task A_request_for_another_streamers_channel_lists_none_of_these_alerts()
    {
        using LinkedChannelsDatabase database = new();
        FakePresenceRegistry presence = new();
        await using (AppDbContext db = database.NewContext())
            await NewQueue(db, presence)
                .EnqueueAsync(
                    LinkedChannelsDatabase.YouTube,
                    "youtube",
                    "supporter.tip",
                    new { user = "Viewer" }
                );

        await using AppDbContext request = database.NewRequestContext(
            LinkedChannelsDatabase.UnlinkedYouTube
        );
        Result<AlertQueueDto> queue = await NewQueue(request, presence)
            .GetQueueAsync(LinkedChannelsDatabase.UnlinkedYouTube);

        queue.Value.Entries.Should().BeEmpty();
    }

    /// <summary>A presence registry the test fully controls — real hub group logic is proven elsewhere.</summary>
    private sealed class FakePresenceRegistry : IOverlayPresenceRegistry
    {
        public bool Attached { get; set; }

        public bool IsWidgetAttached(Guid broadcasterId, Guid widgetId) => Attached;

        public bool IsOverlayConnected(Guid broadcasterId) => Attached;

        public string? GetAudioTarget(Guid broadcasterId) => null;

        public bool IsAudioSourceConnected(Guid broadcasterId) => false;
    }

    [Fact]
    public async Task Enqueue_writes_a_queued_alert_with_zero_widgets_ever_installed_manually()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        await SeedAlertsGalleryItemAsync(database);

        FakePresenceRegistry presence = new() { Attached = false };
        IWidgetEventNotifier notifier = Substitute.For<IWidgetEventNotifier>();

        await using WidgetTestDbContext db = database.NewContext();
        // No widget row exists yet for this channel at all — the streamer never browsed the gallery.
        (await db.Widgets.CountAsync(w => w.BroadcasterId == channel))
            .Should()
            .Be(0);

        AlertQueueService service = new(
            db,
            NewWidgetService(db, presence),
            presence,
            notifier,
            Clock,
            NoLockdown
        );

        Result<AlertQueueEntryDto> result = await service.EnqueueAsync(
            channel,
            "patreon",
            "supporter.tip",
            new { user = "GenerousGoat", amount = 5.00m }
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Provider.Should().Be("patreon");
        result.Value.Kind.Should().Be("supporter.tip");
        result.Value.Status.Should().Be(AlertQueueStatus.Queued);

        // The row is real and durable — proven by re-reading it from a fresh context, not the same instance
        // that wrote it.
        await using WidgetTestDbContext verifyDb = database.NewContext();
        AlertQueueEntry stored = await verifyDb.AlertQueueEntries.SingleAsync(e =>
            e.BroadcasterId == channel
        );
        stored.Provider.Should().Be("patreon");
        stored.Status.Should().Be(AlertQueueStatus.Queued);

        // The alert surface was auto-provisioned as a side effect (never a manual gallery install) —
        // exactly one system widget row now exists, with Source stamped first_party like every other
        // auto-provisioned system surface.
        Widget surface = await verifyDb.Widgets.SingleAsync(w => w.BroadcasterId == channel);
        surface.Source.Should().Be("first_party");
    }

    [Fact]
    public async Task Two_different_providers_land_in_one_ordered_queue_each_attributed_to_its_own_provider()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        await SeedAlertsGalleryItemAsync(database);

        FakePresenceRegistry presence = new() { Attached = false };
        IWidgetEventNotifier notifier = Substitute.For<IWidgetEventNotifier>();

        await using WidgetTestDbContext db = database.NewContext();
        AlertQueueService service = new(
            db,
            NewWidgetService(db, presence),
            presence,
            notifier,
            Clock,
            NoLockdown
        );

        await service.EnqueueAsync(channel, "patreon", "supporter.tip", new { user = "A" });
        Clock.Advance(TimeSpan.FromSeconds(1));
        await service.EnqueueAsync(channel, "shopify", "supporter.merch", new { user = "B" });

        Result<AlertQueueDto> queue = await service.GetQueueAsync(channel);

        queue.IsSuccess.Should().BeTrue(queue.ErrorMessage);
        // ONE queue, not two per-platform lists — both providers show up in the same result set.
        queue.Value.Entries.Should().HaveCount(2);
        queue.Value.Entries.Select(e => e.Provider).Should().BeEquivalentTo(["patreon", "shopify"]);
        // Most-recent-first ordering, and each row keeps its own provider — a Kick sub and a Patreon
        // pledge are never merged or re-labelled into a single generic "alert" origin.
        queue.Value.Entries[0].Provider.Should().Be("shopify");
        queue.Value.Entries[0].Kind.Should().Be("supporter.merch");
        queue.Value.Entries[1].Provider.Should().Be("patreon");
        queue.Value.Entries[1].Kind.Should().Be("supporter.tip");
    }

    [Fact]
    public async Task No_overlay_connected_reports_queued_never_delivered_and_never_pushes()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        await SeedAlertsGalleryItemAsync(database);

        FakePresenceRegistry presence = new() { Attached = false };
        IWidgetEventNotifier notifier = Substitute.For<IWidgetEventNotifier>();

        await using WidgetTestDbContext db = database.NewContext();
        AlertQueueService service = new(
            db,
            NewWidgetService(db, presence),
            presence,
            notifier,
            Clock,
            NoLockdown
        );

        Result<AlertQueueEntryDto> result = await service.EnqueueAsync(
            channel,
            "treatstream",
            "supporter.tip",
            new { user = "NoOneIsWatching" }
        );

        result.Value.Status.Should().Be(AlertQueueStatus.Queued);
        result.Value.DeliveredAt.Should().BeNull();
        await notifier
            .DidNotReceiveWithAnyArgs()
            .SendWidgetEventAsync(default, default, default!, default);

        Result<AlertQueueDto> queue = await service.GetQueueAsync(channel);
        queue.Value.OverlayConnected.Should().BeFalse();
    }

    [Fact]
    public async Task A_connected_overlay_actually_receives_the_push_and_only_then_is_marked_delivered()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        await SeedAlertsGalleryItemAsync(database);

        FakePresenceRegistry presence = new() { Attached = true };
        IWidgetEventNotifier notifier = Substitute.For<IWidgetEventNotifier>();

        await using WidgetTestDbContext db = database.NewContext();
        AlertQueueService service = new(
            db,
            NewWidgetService(db, presence),
            presence,
            notifier,
            Clock,
            NoLockdown
        );

        Result<AlertQueueEntryDto> result = await service.EnqueueAsync(
            channel,
            "twitch",
            "follow",
            new { user = "PogChamp42" }
        );

        result.Value.Status.Should().Be(AlertQueueStatus.Delivered);
        result.Value.DeliveredAt.Should().NotBeNull();
        await notifier
            .Received(1)
            .SendWidgetEventAsync(
                channel,
                Arg.Any<Guid>(),
                "follow",
                Arg.Any<object?>(),
                Arg.Any<CancellationToken>()
            );

        Result<AlertQueueDto> queue = await service.GetQueueAsync(channel);
        queue.Value.OverlayConnected.Should().BeTrue();
    }

    [Fact]
    public async Task A_turned_off_alerts_widget_gets_no_push_even_with_a_page_attached_and_the_entry_stays_queued()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        await SeedAlertsGalleryItemAsync(database);

        FakePresenceRegistry presence = new() { Attached = true };
        IWidgetEventNotifier notifier = Substitute.For<IWidgetEventNotifier>();

        await using WidgetTestDbContext db = database.NewContext();
        Result<WidgetDetail> surface = await NewWidgetService(db, presence)
            .EnsureSystemWidgetAsync(channel.ToString(), "alerts");
        surface.IsSuccess.Should().BeTrue(surface.ErrorMessage);
        await db
            .Widgets.Where(w => w.Id == surface.Value.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.IsEnabled, false));
        db.ChangeTracker.Clear();

        AlertQueueService service = new(
            db,
            NewWidgetService(db, presence),
            presence,
            notifier,
            Clock,
            NoLockdown
        );

        Result<AlertQueueEntryDto> result = await service.EnqueueAsync(
            channel,
            "twitch",
            "follow",
            new { user = "TooLate" }
        );

        result.Value.Status.Should().Be(AlertQueueStatus.Queued);
        result.Value.DeliveredAt.Should().BeNull();
        await notifier
            .DidNotReceiveWithAnyArgs()
            .SendWidgetEventAsync(default, default, default!, default);

        await using WidgetTestDbContext verifyDb = database.NewContext();
        AlertQueueEntry stored = await verifyDb.AlertQueueEntries.SingleAsync(e =>
            e.BroadcasterId == channel
        );
        stored.Status.Should().Be(AlertQueueStatus.Queued);
        stored.DeliveredAt.Should().BeNull();
    }

    [Fact]
    public async Task An_alerts_widget_not_subscribed_to_the_event_gets_no_push_and_the_entry_stays_queued()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        await SeedChannelAsync(database, channel);
        await SeedAlertsGalleryItemAsync(database);

        FakePresenceRegistry presence = new() { Attached = true };
        IWidgetEventNotifier notifier = Substitute.For<IWidgetEventNotifier>();

        await using WidgetTestDbContext db = database.NewContext();
        AlertQueueService service = new(
            db,
            NewWidgetService(db, presence),
            presence,
            notifier,
            Clock,
            NoLockdown
        );

        // "raid" is not in the seeded alerts widget's default event list.
        Result<AlertQueueEntryDto> result = await service.EnqueueAsync(
            channel,
            "twitch",
            "raid",
            new { user = "Raider" }
        );

        result.Value.Status.Should().Be(AlertQueueStatus.Queued);
        await notifier
            .DidNotReceiveWithAnyArgs()
            .SendWidgetEventAsync(default, default, default!, default);
    }
}
