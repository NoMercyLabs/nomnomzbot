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
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Domain.Integrations.Events;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Eventing.EventHandlers;
using NomNomzBot.Infrastructure.Tests.Platform.Eventing;
using NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix;

namespace NomNomzBot.Infrastructure.Tests.Notifications;

/// <summary>
/// The whole road for the streamer: Twitch revokes eight chat topics and one own topic, the inbox shows one entry
/// per state, and each entry goes away when its own state ends, with no restart.
/// </summary>
public sealed class BotBannedAndDisconnectedInboxTests
{
    private static readonly Guid ChannelId = Guid.Parse("0192b000-0000-7000-8000-0000000000c2");
    private const string BotId = "900";
    private const string BotLogin = "my_channel_bot";

    private readonly FakeTimeProvider _clock = new(new(2026, 12, 24, 1, 0, 0, TimeSpan.Zero));
    private readonly CapturingEventBus _bus = new();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Nine_revocations_give_two_entries_that_leave_one_by_one(bool banFirst)
    {
        await using ActionRequiredInboxServiceTestDbContext db = await SeedAsync();
        EventSubRevokedEventHandler handler = new(
            db,
            _bus,
            _clock,
            NullLogger<EventSubRevokedEventHandler>.Instance
        );
        TwitchEventSubHostedService service = await RevocationReplay.SendAsync(
            db,
            ChannelId,
            BotId,
            handler,
            _clock,
            banFirst
        );

        List<ActionRequiredItemDto> both = await ItemsAsync(db);
        both.Select(item => item.Kind)
            .Should()
            .BeEquivalentTo("bot_banned", "integration_token_dead");
        both.Single(item => item.Kind == "bot_banned")
            .Parameters.Should()
            .Contain("botName", BotLogin);
        _bus.EventsOf<IntegrationNeedsReauthEvent>().Should().ContainSingle();

        IntegrationConnection signIn = await db.IntegrationConnections.SingleAsync(c =>
            c.BroadcasterId == ChannelId
        );
        signIn.Status = AuthEnums.IntegrationStatus.Connected;
        await db.SaveChangesAsync();
        (await ItemsAsync(db)).Should().ContainSingle().Which.Kind.Should().Be("bot_banned");

        RecordingChangeNotifier inbox = new();
        await new EventSubBotUnbannedHandler(db, service, inbox).HandleAsync(Unbanned(BotId));

        (await ItemsAsync(db)).Should().BeEmpty();
        inbox.Signalled.Should().Equal(ChannelId);
        (await ChatTopicsAsync(db))
            .Should()
            .HaveCount(8)
            .And.OnlyContain(row => row.Status == "enabled" && row.Enabled);
    }

    [Fact]
    public async Task An_unban_of_somebody_else_lifts_nothing()
    {
        await using ActionRequiredInboxServiceTestDbContext db = await SeedAsync();
        await RevokedBotSeed.BanAsync(db, ChannelId, BotId, _clock.GetUtcNow().UtcDateTime);
        TwitchEventSubReconnectTests.RecordingEventSubTransport transport = new();
        TwitchEventSubHostedService service = TwitchEventSubReconnectTests.CreateService(
            db,
            transport,
            _bus,
            _clock
        );
        RecordingChangeNotifier inbox = new();

        await new EventSubBotUnbannedHandler(db, service, inbox).HandleAsync(Unbanned("viewer-1"));

        (await ItemsAsync(db)).Should().ContainSingle().Which.Kind.Should().Be("bot_banned");
        inbox.Signalled.Should().BeEmpty();
        transport.CreatedTypes.Should().BeEmpty();
    }

    private static UserUnbannedEvent Unbanned(string twitchUserId) =>
        new()
        {
            BroadcasterId = ChannelId,
            TargetUserId = twitchUserId,
            ModeratorUserId = "100",
        };

    private async Task<List<ActionRequiredItemDto>> ItemsAsync(
        ActionRequiredInboxServiceTestDbContext db
    ) => (await ActionRequiredInboxHarness.Create(db, _clock).GetItemsAsync(ChannelId)).Value;

    private static async Task<List<EventSubSubscription>> ChatTopicsAsync(
        ActionRequiredInboxServiceTestDbContext db
    )
    {
        List<EventSubSubscription> rows = await db.EventSubSubscriptions.ToListAsync();
        return [.. rows.Where(r => EventSubConditionBuilder.ChatReadEvents.Contains(r.EventType))];
    }

    private static async Task<ActionRequiredInboxServiceTestDbContext> SeedAsync()
    {
        ActionRequiredInboxServiceTestDbContext db = ActionRequiredInboxServiceTestDbContext.New();
        db.Channels.Add(
            new()
            {
                Id = ChannelId,
                Name = "streamer",
                NameNormalized = "streamer",
                TwitchChannelId = "100",
                IsOnboarded = true,
                BotChoice = AuthEnums.BotChoice.Shared,
                BotIsModerator = true,
                BotModeratorStatusBotUserId = BotId,
            }
        );
        db.BotAccounts.Add(
            new()
            {
                IdentityType = AuthEnums.BotIdentityType.Shared,
                Platform = AuthEnums.Platform.Twitch,
                BotUserId = BotId,
                BotUsername = BotLogin,
                ConnectionId = Guid.NewGuid(),
            }
        );
        db.IntegrationConnections.AddRange(
            new()
            {
                BroadcasterId = ChannelId,
                Provider = AuthEnums.IntegrationProvider.Twitch,
                ProviderAccountId = "100",
                Status = AuthEnums.IntegrationStatus.Connected,
            },
            new()
            {
                Provider = "twitch_bot",
                ProviderAccountId = BotId,
                Status = AuthEnums.IntegrationStatus.Connected,
            }
        );
        await db.SaveChangesAsync();
        return db;
    }
}
