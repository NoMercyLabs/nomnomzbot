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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat.YouTube;
using NomNomzBot.Infrastructure.Tests.Notifications;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat.YouTube;

/// <summary>
/// A bot line to YouTube while the streamer is offline is not sent (YouTube has no chat then). The streamer
/// must hear about it once per offline period, on the PRIMARY channel that holds the YouTube connection —
/// the channel whose inbox they read — and again only after a new live period ended.
/// </summary>
public sealed class YouTubeOfflineSendNotifierTests
{
    private static readonly Guid Owner = Guid.Parse("0199d000-0000-7000-8000-0000000000f0");
    private static readonly Guid Primary = Guid.Parse("0199d000-0000-7000-8000-0000000000f1");
    private static readonly Guid YouTubeTenant = Guid.Parse("0199d000-0000-7000-8000-0000000000f2");
    private static readonly DateTimeOffset T0 = new(2026, 12, 10, 20, 0, 0, TimeSpan.Zero);

    private static async Task<ActionRequiredInboxServiceTestDbContext> SeedAsync()
    {
        ActionRequiredInboxServiceTestDbContext db = ActionRequiredInboxServiceTestDbContext.New();
        db.Channels.Add(
            new()
            {
                Id = Primary,
                OwnerUserId = Owner,
                Name = "streamer",
                NameNormalized = "streamer",
                TwitchChannelId = "1001",
            }
        );
        db.Channels.Add(
            new()
            {
                Id = YouTubeTenant,
                OwnerUserId = Owner,
                Provider = AuthEnums.Platform.YouTube,
                ExternalChannelId = "UCstreamer",
                Name = "streamer-yt",
                NameNormalized = "streamer-yt",
            }
        );
        db.IntegrationConnections.Add(
            new()
            {
                BroadcasterId = Primary,
                Provider = AuthEnums.IntegrationProvider.YouTube,
                Status = AuthEnums.IntegrationStatus.Connected,
            }
        );
        await db.SaveChangesAsync();
        return db;
    }

    [Fact]
    public async Task Two_offline_sends_tell_the_primary_channel_once()
    {
        await using ActionRequiredInboxServiceTestDbContext db = await SeedAsync();
        IEventBus bus = Substitute.For<IEventBus>();
        YouTubeOfflineSendNotifier notifier = new(
            db,
            new YouTubeLiveChatSessionRegistry(),
            bus,
            new FakeTimeProvider(T0)
        );

        await notifier.NotifyDroppedAsync(YouTubeTenant);
        await notifier.NotifyDroppedAsync(YouTubeTenant);

        await bus.Received(1)
            .PublishAsync(
                Arg.Is<YouTubeChatSendOfflineEvent>(e =>
                    e.BroadcasterId == Primary
                    && e.YouTubeChannelId == YouTubeTenant
                    && e.OccurredAt == T0
                ),
                Arg.Any<CancellationToken>()
            );
        bus.ReceivedCalls().Should().ContainSingle("the second offline send stays quiet");
    }

    [Fact]
    public async Task A_new_offline_period_after_a_live_one_tells_the_streamer_again()
    {
        await using ActionRequiredInboxServiceTestDbContext db = await SeedAsync();
        IEventBus bus = Substitute.For<IEventBus>();
        YouTubeLiveChatSessionRegistry sessions = new();
        YouTubeOfflineSendNotifier notifier = new(db, sessions, bus, new FakeTimeProvider(T0));

        await notifier.NotifyDroppedAsync(YouTubeTenant);
        sessions.SetLive(YouTubeTenant, Primary, "chat-1");
        sessions
            .ReleaseOfflineSendNotice(YouTubeTenant)
            .Should()
            .BeTrue("a notice was open, so going live must clear it");
        sessions.SetOffline(YouTubeTenant);
        await notifier.NotifyDroppedAsync(YouTubeTenant);

        await bus.Received(2)
            .PublishAsync(Arg.Any<YouTubeChatSendOfflineEvent>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Going_live_without_an_open_notice_has_nothing_to_clear()
    {
        YouTubeLiveChatSessionRegistry sessions = new();

        sessions.ReleaseOfflineSendNotice(YouTubeTenant).Should().BeFalse();
    }
}
