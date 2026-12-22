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
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Twitch.EventSub;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Infrastructure.EventStore;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Eventing.Translators;
using NomNomzBot.Infrastructure.Tests.EventStore;
using NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Platform.Eventing;

/// <summary>
/// The dispatcher runs the spam gate on the viewer text of a Bits use, an automatic reward and a custom
/// Power-up before the translator publishes the event. Spam text is journaled (the record stays) but nothing
/// of it is published; clean text and an event without text go through as before.
/// </summary>
public sealed class NotificationDispatcherSpamGateTests
{
    private static readonly FakeTimeProvider Clock = new(new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
    private const string Spam = "free viewers at spam.example";

    private static EventSubNotification Notification(string type, string payload)
    {
        using JsonDocument doc = JsonDocument.Parse(payload);
        return new()
        {
            MessageId = Guid.NewGuid().ToString(),
            MessageTimestamp = new(2026, 12, 1, 11, 30, 0, TimeSpan.Zero),
            SubscriptionType = type,
            SubscriptionVersion = "1",
            SubscriptionId = "test-subscription",
            BroadcasterId = Guid.Parse("0192a000-0000-7000-8000-00000000d506"),
            TwitchBroadcasterUserId = "twitch-123",
            Event = doc.RootElement.Clone(),
        };
    }

    private static string BitsPayload(string? text) =>
        JsonSerializer.Serialize(
            new
            {
                id = "b-1",
                user_id = "42",
                user_login = "baron",
                user_name = "Baron",
                bits = 100,
                type = "cheer",
                message = new { text },
            }
        );

    private static async Task<(
        CapturingEventBus Bus,
        IViewerTextSpamGate Gate,
        Result<NotificationDispatchResult> Result
    )> DispatchAsync(EventSubNotification notification, bool spam)
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        CapturingEventBus bus = new();
        IViewerTextSpamGate gate = Substitute.For<IViewerTextSpamGate>();
        gate.BlocksAsync(Arg.Any<ViewerTextEntry>(), Arg.Any<CancellationToken>()).Returns(spam);
        await using EventStoreTestDbContext db = database.NewContext();
        EventStoreTestUnitOfWork uow = new(db);
        EventJournalService journal = new(
            db,
            new TenantSequenceAllocator(db),
            uow,
            Clock,
            new PassthroughEventPayloadProtector(),
            Substitute.For<ICurrentUserService>()
        );
        NotificationDispatcher dispatcher = new(
            journal,
            bus,
            new EventSubTranslatorRegistry([new ChannelBitsUseTranslator(bus, Clock)]),
            new DuplicateNotificationSuppressor(db),
            Clock,
            NullLogger<NotificationDispatcher>.Instance,
            gate
        );
        Result<NotificationDispatchResult> result = await dispatcher.DispatchAsync(notification);
        return (bus, gate, result);
    }

    [Fact]
    public async Task Spam_in_a_bits_message_is_journaled_but_never_published()
    {
        (
            CapturingEventBus bus,
            IViewerTextSpamGate gate,
            Result<NotificationDispatchResult> result
        ) = await DispatchAsync(Notification("channel.bits.use", BitsPayload(Spam)), true);

        result.IsSuccess.Should().BeTrue();
        bus.EventsOf<BitsUsedEvent>().Should().BeEmpty();
        await gate.Received(1)
            .BlocksAsync(
                Arg.Is<ViewerTextEntry>(entry =>
                    entry.PlatformUserId == "42"
                    && entry.UserLogin == "baron"
                    && entry.DisplayName == "Baron"
                    && entry.Text == Spam
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Clean_text_is_published_as_before()
    {
        (CapturingEventBus bus, IViewerTextSpamGate _, Result<NotificationDispatchResult> _) =
            await DispatchAsync(
                Notification("channel.bits.use", BitsPayload("nice stream")),
                false
            );

        bus.EventsOf<BitsUsedEvent>()
            .Should()
            .ContainSingle()
            .Which.MessageText.Should()
            .Be("nice stream");
    }

    [Fact]
    public async Task A_bits_use_without_text_never_calls_the_gate()
    {
        (CapturingEventBus bus, IViewerTextSpamGate gate, Result<NotificationDispatchResult> _) =
            await DispatchAsync(Notification("channel.bits.use", BitsPayload(null)), true);

        await gate.DidNotReceiveWithAnyArgs().BlocksAsync(default!);
        bus.EventsOf<BitsUsedEvent>().Should().ContainSingle();
    }
}
