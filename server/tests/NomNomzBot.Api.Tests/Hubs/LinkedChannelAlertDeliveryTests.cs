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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Alerts.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Infrastructure.Alerts.Services;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// The streamer has one set of overlays, on the Twitch channel. An alert from the linked YouTube channel shows
/// there exactly once, also when overlays exist on both channels.
/// </summary>
public sealed class LinkedChannelAlertDeliveryTests : IAsyncLifetime
{
    private static readonly Guid Twitch = Guid.Parse("0199c100-0000-7000-8000-0000000000c1");
    private static readonly Guid YouTube = Guid.Parse("0199c100-0000-7000-8000-0000000000c2");
    private static readonly Guid UnlinkedYouTube = Guid.Parse(
        "0199c100-0000-7000-8000-0000000000c3"
    );
    private static readonly List<string> Subscriptions =
    [
        "cheer",
        "subscription",
        "event_response",
    ];
    private static readonly FakeTimeProvider Clock = new(
        new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero)
    );

    private readonly WidgetTestDbContext _db = WidgetTestDbContext.New();
    private readonly Dictionary<Guid, Guid> _alertsWidgets = [];
    private readonly Dictionary<Guid, Guid> _customWidgets = [];
    private readonly List<(Guid Channel, Guid Widget)> _pushes = [];
    private readonly List<Guid> _feeds = [];
    private readonly IWidgetNotifier _notifier = Substitute.For<IWidgetNotifier>();
    private readonly ILockdownService _lockdown = Substitute.For<ILockdownService>();

    public async Task InitializeAsync()
    {
        Guid streamer = Guid.CreateVersion7();
        AddChannel(Twitch, streamer, AuthEnums.Platform.Twitch);
        AddChannel(YouTube, streamer, AuthEnums.Platform.YouTube);
        AddChannel(UnlinkedYouTube, Guid.CreateVersion7(), AuthEnums.Platform.YouTube);
        await _db.SaveChangesAsync();

        _notifier
            .SendWidgetEventAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<WidgetEventDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Task.CompletedTask)
            .AndDoes(call =>
                _pushes.Add((Guid.Parse(call.ArgAt<string>(0)), Guid.Parse(call.ArgAt<string>(1))))
            );
        _notifier
            .BroadcastOverlayEventAsync(
                Arg.Any<string>(),
                Arg.Any<OverlayEventDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Task.CompletedTask)
            .AndDoes(call => _feeds.Add(Guid.Parse(call.ArgAt<string>(0))));
    }

    public async Task DisposeAsync() => await _db.DisposeAsync();

    [Fact]
    public async Task A_super_chat_shows_once_on_the_twitch_channels_overlays()
    {
        await SuperChatAsync(YouTube);

        await AlertShownOnceOnAsync(Twitch, "cheer");
    }

    [Fact]
    public async Task A_new_member_shows_once_on_the_twitch_channels_overlays()
    {
        await NewMemberAsync(YouTube);

        await AlertShownOnceOnAsync(Twitch, "subscription");
    }

    [Fact]
    public async Task A_super_chat_without_a_linked_owner_shows_on_the_channels_own_overlays()
    {
        await SuperChatAsync(UnlinkedYouTube);

        await AlertShownOnceOnAsync(UnlinkedYouTube, "cheer");
    }

    [Fact]
    public async Task A_locked_down_youtube_chat_keeps_its_alert_queued_on_the_twitch_channel()
    {
        _lockdown
            .IsOutputSilencedAsync(YouTube, LockdownOutput.Alerts, Arg.Any<CancellationToken>())
            .Returns(true);

        await NewQueue().EnqueueAsync(YouTube, "youtube", "cheer", new { user = "Raider" });

        AlertQueueEntry entry = await _db.AlertQueueEntries.SingleAsync();
        entry.BroadcasterId.Should().Be(Twitch);
        entry.Status.Should().Be(AlertQueueStatus.Queued);
        _pushes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_replayed_super_chat_shows_on_the_twitch_channels_overlays_again()
    {
        CheerEvent superChat = await SuperChatAsync(YouTube);
        _pushes.Clear();

        int shown = await new RenderedAlertReplayer(_db, _notifier).ResendAsync(
            YouTube,
            superChat.EventId.ToString(),
            includeTts: false
        );

        shown.Should().Be(2);
        _pushes
            .Should()
            .BeEquivalentTo([(Twitch, _alertsWidgets[Twitch]), (Twitch, _customWidgets[Twitch])]);
    }

    [Fact]
    public async Task An_event_response_for_youtube_shows_on_the_twitch_channels_overlays()
    {
        await new EventResponseOverlayNotifierAdapter(_notifier, _db).NotifyAsync(
            YouTube,
            "cheer",
            "Thank you!",
            new Dictionary<string, string>()
        );

        _feeds.Should().Equal(Twitch);
        _pushes
            .Should()
            .BeEquivalentTo([(Twitch, _alertsWidgets[Twitch]), (Twitch, _customWidgets[Twitch])]);
    }

    private async Task AlertShownOnceOnAsync(Guid channel, string kind)
    {
        AlertQueueEntry entry = await _db.AlertQueueEntries.SingleAsync();
        entry.BroadcasterId.Should().Be(channel);
        entry.Provider.Should().Be("youtube");
        entry.Kind.Should().Be(kind);
        entry.Status.Should().Be(AlertQueueStatus.Delivered);
        _feeds.Should().Equal(channel);
        _pushes
            .Should()
            .BeEquivalentTo([
                (channel, _alertsWidgets[channel]),
                (channel, _customWidgets[channel]),
            ]);
    }

    private async Task<CheerEvent> SuperChatAsync(Guid channel)
    {
        CheerEvent superChat = new()
        {
            BroadcasterId = channel,
            Provider = AuthEnums.Platform.YouTube,
            UserId = "UC-viewer",
            UserDisplayName = "Viewer",
            Bits = 500,
            Message = "Great stream",
            IsAnonymous = false,
            Currency = "USD",
            AmountDisplay = "$5.00",
        };
        await new CheerBroadcastHandler(
            Substitute.For<IDashboardNotifier>(),
            _db,
            _notifier,
            NewQueue(),
            AlertsSurfaces()
        ).HandleAsync(superChat);
        return superChat;
    }

    private Task NewMemberAsync(Guid channel) =>
        new NewSubscriptionBroadcastHandler(
            Substitute.For<IDashboardNotifier>(),
            _db,
            _notifier,
            NewQueue(),
            AlertsSurfaces()
        ).HandleAsync(
            new()
            {
                BroadcasterId = channel,
                Provider = AuthEnums.Platform.YouTube,
                UserId = "UC-member",
                UserDisplayName = "Member",
                Tier = "1000",
            }
        );

    private IWidgetService AlertsSurfaces() =>
        WidgetServiceStubs.AlertsSurfaces(_alertsWidgets, Subscriptions);

    private AlertQueueService NewQueue()
    {
        IOverlayPresenceRegistry presence = Substitute.For<IOverlayPresenceRegistry>();
        presence.IsWidgetAttached(Arg.Any<Guid>(), Arg.Any<Guid>()).Returns(true);
        IWidgetEventNotifier surfaceNotifier = Substitute.For<IWidgetEventNotifier>();
        surfaceNotifier
            .SendWidgetEventAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<object?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Task.CompletedTask)
            .AndDoes(call => _pushes.Add((call.ArgAt<Guid>(0), call.ArgAt<Guid>(1))));
        return new(_db, AlertsSurfaces(), presence, surfaceNotifier, Clock, _lockdown);
    }

    private void AddChannel(Guid id, Guid ownerUserId, string provider)
    {
        string name = $"{provider}-{id:N}";
        _db.Channels.Add(
            new()
            {
                Id = id,
                OwnerUserId = ownerUserId,
                Provider = provider,
                ExternalChannelId = name,
                Name = name,
                NameNormalized = name,
                OverlayToken = id.ToString("N"),
            }
        );
        _alertsWidgets[id] = AddWidget(id, "Alerts");
        _customWidgets[id] = AddWidget(id, "My own overlay");
    }

    private Guid AddWidget(Guid channel, string name)
    {
        Guid id = Guid.CreateVersion7();
        _db.Widgets.Add(
            new()
            {
                Id = id,
                BroadcasterId = channel,
                Name = name,
                IsEnabled = true,
                EventSubscriptions = [.. Subscriptions],
            }
        );
        return id;
    }
}
