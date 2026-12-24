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
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Domain.Integrations.Events;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Domain.Twitch.Events;
using NomNomzBot.Infrastructure.Platform.Eventing.EventHandlers;
using NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix;

namespace NomNomzBot.Infrastructure.Tests.Platform.Eventing.EventHandlers;

/// <summary>
/// S034: proves the reactive half of EventSub revocation — the exact gap the finding described ("a revoked
/// authorization leaves the tenant looking fine while receiving nothing"). Every assertion is on a persisted
/// state change or a published event, never a log line.
/// </summary>
public sealed class EventSubRevokedEventHandlerTests
{
    private static readonly Guid Broadcaster = Guid.CreateVersion7();

    private static (
        EventSubRevokedEventHandler Handler,
        EventSubTestDbContext Db,
        CapturingEventBus Bus
    ) Build()
    {
        EventSubTestDbContext db = EventSubTestDbContext.New();
        CapturingEventBus bus = new();
        FakeTimeProvider clock = new(new(2026, 8, 23, 12, 0, 0, TimeSpan.Zero));
        EventSubRevokedEventHandler handler = new(
            db,
            bus,
            clock,
            NullLogger<EventSubRevokedEventHandler>.Instance
        );
        return (handler, db, bus);
    }

    private static void SeedConnection(EventSubTestDbContext db, Guid broadcaster, string status)
    {
        db.IntegrationConnections.Add(
            new()
            {
                BroadcasterId = broadcaster,
                Provider = "twitch",
                ProviderAccountId = "twitch-1",
                Status = status,
                ConsecutiveFailureCount = 0,
            }
        );
        db.SaveChanges();
    }

    private static EventSubRevokedEvent RevokedEvent(Guid broadcaster, string status) =>
        new()
        {
            BroadcasterId = broadcaster,
            TwitchSubscriptionId = "sub-1",
            EventType = "channel.follow",
            Status = status,
        };

    [Fact]
    public async Task Authorization_revoked_flips_the_connection_to_needs_reauth_without_a_chat_line()
    {
        (EventSubRevokedEventHandler handler, EventSubTestDbContext db, CapturingEventBus bus) =
            Build();
        SeedConnection(db, Broadcaster, AuthEnums.IntegrationStatus.Connected);

        await handler.HandleAsync(RevokedEvent(Broadcaster, "authorization_revoked"));

        IntegrationConnection connection = db.IntegrationConnections.Single(c =>
            c.BroadcasterId == Broadcaster
        );
        connection.Status.Should().Be(AuthEnums.IntegrationStatus.NeedsReauth);
        connection
            .ConsecutiveFailureCount.Should()
            .Be(0, "no refresh failed: the streamer took the access away");
        connection.LastErrorAt.Should().NotBeNull();

        IntegrationNeedsReauthEvent told = bus
            .Published.Should()
            .ContainSingle()
            .Which.Should()
            .BeOfType<IntegrationNeedsReauthEvent>()
            .Subject;
        told.BroadcasterId.Should().Be(Broadcaster);
        told.ConnectionId.Should().Be(connection.Id);
        told.Provider.Should().Be("twitch");
        told.ConsecutiveFailureCount.Should().Be(0);
    }

    [Fact]
    public async Task Authorization_revoked_retires_the_channels_own_topics_and_leaves_the_bots_topics()
    {
        (EventSubRevokedEventHandler handler, EventSubTestDbContext db, _) = Build();
        SeedConnection(db, Broadcaster, AuthEnums.IntegrationStatus.Connected);
        foreach (string eventType in new[] { "channel.follow", "channel.chat.message" })
            db.EventSubSubscriptions.Add(
                new()
                {
                    BroadcasterId = Broadcaster,
                    Provider = "twitch",
                    EventType = eventType,
                    Version = "1",
                    Transport = "websocket",
                    Status = "enabled",
                    Enabled = true,
                }
            );
        await db.SaveChangesAsync();

        await handler.HandleAsync(RevokedEvent(Broadcaster, "authorization_revoked"));

        EventSubSubscription follow = db.EventSubSubscriptions.Single(s =>
            s.EventType == "channel.follow"
        );
        (follow.Status, follow.Enabled, follow.LastError)
            .Should()
            .Be(("revoked", false, "authorization_revoked"));
        EventSubSubscription chatMessage = db.EventSubSubscriptions.Single(s =>
            s.EventType == "channel.chat.message"
        );
        (chatMessage.Status, chatMessage.Enabled).Should().Be(("enabled", true));
    }

    [Fact]
    public async Task A_ban_never_marks_the_streamers_own_sign_in_as_broken()
    {
        (EventSubRevokedEventHandler handler, EventSubTestDbContext db, CapturingEventBus bus) =
            Build();
        SeedConnection(db, Broadcaster, AuthEnums.IntegrationStatus.Connected);

        await handler.HandleAsync(RevokedEvent(Broadcaster, "chat_user_banned"));

        IntegrationConnection connection = db.IntegrationConnections.Single();
        connection.Status.Should().Be(AuthEnums.IntegrationStatus.Connected);
        connection.LastErrorAt.Should().BeNull();
        bus.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task User_removed_also_flips_the_connection_to_needs_reauth()
    {
        (EventSubRevokedEventHandler handler, EventSubTestDbContext db, _) = Build();
        SeedConnection(db, Broadcaster, AuthEnums.IntegrationStatus.Connected);

        await handler.HandleAsync(RevokedEvent(Broadcaster, "user_removed"));

        db.IntegrationConnections.Single(c => c.BroadcasterId == Broadcaster)
            .Status.Should()
            .Be(AuthEnums.IntegrationStatus.NeedsReauth);
    }

    [Fact]
    public async Task Version_removed_leaves_the_connection_untouched()
    {
        // version_removed is API-version housekeeping, not a lost authorization — flipping the connection here
        // would falsely tell the streamer to reconnect when the token is still perfectly valid.
        (EventSubRevokedEventHandler handler, EventSubTestDbContext db, CapturingEventBus bus) =
            Build();
        SeedConnection(db, Broadcaster, AuthEnums.IntegrationStatus.Connected);

        await handler.HandleAsync(RevokedEvent(Broadcaster, "version_removed"));

        db.IntegrationConnections.Single(c => c.BroadcasterId == Broadcaster)
            .Status.Should()
            .Be(AuthEnums.IntegrationStatus.Connected);
        bus.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task An_already_needs_reauth_connection_is_not_re_notified()
    {
        (EventSubRevokedEventHandler handler, EventSubTestDbContext db, CapturingEventBus bus) =
            Build();
        SeedConnection(db, Broadcaster, AuthEnums.IntegrationStatus.NeedsReauth);

        await handler.HandleAsync(RevokedEvent(Broadcaster, "authorization_revoked"));

        bus.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task The_platform_sentinel_broadcaster_is_ignored()
    {
        (EventSubRevokedEventHandler handler, EventSubTestDbContext db, CapturingEventBus bus) =
            Build();

        await handler.HandleAsync(RevokedEvent(Guid.Empty, "authorization_revoked"));

        db.IntegrationConnections.Should().BeEmpty();
        bus.Published.Should().BeEmpty();
    }
}
