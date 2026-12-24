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

using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Twitch.Events;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Eventing.EventHandlers;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Platform.Eventing;

/// <summary>
/// Replays what Twitch sent when one streamer banned the bot and disconnected it: eight chat topics revoked with
/// <c>chat_user_banned</c> and one own topic with <c>authorization_revoked</c>, through the real services.
/// </summary>
internal static class RevocationReplay
{
    private const string OwnTopic = "channel.follow";

    public static async Task<TwitchEventSubHostedService> SendAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        string botTwitchUserId,
        EventSubRevokedEventHandler handler,
        TimeProvider clock,
        bool banFirst
    )
    {
        await SeedLiveTopicsAsync(db, broadcasterId, botTwitchUserId, clock);
        IEventBus bus = Substitute.For<IEventBus>();
        bus.PublishAsync(Arg.Any<EventSubRevokedEvent>(), Arg.Any<CancellationToken>())
            .Returns(call => handler.HandleAsync(call.Arg<EventSubRevokedEvent>()));
        TwitchEventSubHostedService service = TwitchEventSubReconnectTests.CreateService(
            db,
            new TwitchEventSubReconnectTests.RecordingEventSubTransport(),
            bus,
            clock
        );

        List<string> revoked = [.. EventSubConditionBuilder.ChatReadEvents, OwnTopic];
        if (!banFirst)
            revoked.Reverse();
        foreach (string eventType in revoked)
            await service.OnRevocationAsync(
                SubscriptionId(eventType),
                eventType,
                eventType == OwnTopic ? "authorization_revoked" : RevokedBotSeed.BannedReason,
                "100",
                CancellationToken.None
            );
        return service;
    }

    private static async Task SeedLiveTopicsAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        string botTwitchUserId,
        TimeProvider clock
    )
    {
        DateTime now = clock.GetUtcNow().UtcDateTime;
        EventSubConditionBuilder conditions = new();
        foreach (string eventType in EventSubConditionBuilder.ChatReadEvents.Append(OwnTopic))
            db.EventSubSubscriptions.Add(
                new()
                {
                    BroadcasterId = broadcasterId,
                    Provider = "twitch",
                    EventType = eventType,
                    Version = conditions.GetVersion(eventType),
                    Condition = new() { ["user_id"] = botTwitchUserId },
                    Transport = "websocket",
                    Status = "enabled",
                    Enabled = true,
                    TwitchSubscriptionId = SubscriptionId(eventType),
                    CreatedAt = now,
                    UpdatedAt = now,
                }
            );
        await db.SaveChangesAsync();
    }

    private static string SubscriptionId(string eventType) => $"sub-{eventType}";
}
