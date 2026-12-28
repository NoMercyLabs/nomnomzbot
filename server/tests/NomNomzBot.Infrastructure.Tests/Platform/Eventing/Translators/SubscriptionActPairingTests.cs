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
using NomNomzBot.Application.DTOs.Twitch.EventSub;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Eventing.Translators;
using NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix;

namespace NomNomzBot.Infrastructure.Tests.Platform.Eventing.Translators;

/// <summary>
/// Owner, 2026-12-03: "why is moeh listed so many times? its just one resub". A returning subscriber makes Twitch
/// send channel.subscribe and, a second later, channel.subscription.message. Both became their own event, so one
/// resub played two alerts, two TTS lines and two ticker chips. A resub that follows the sub for the same viewer
/// within the window is the same act: only the resub goes out.
/// </summary>
public sealed class SubscriptionActPairingTests
{
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(3);

    private readonly FakeTimeProvider _clock = new(DateTimeOffset.Parse("2026-12-03T14:30:28Z"));
    private readonly CapturingEventBus _bus = new();
    private readonly Guid _tenant = Guid.NewGuid();

    private (
        ChannelSubscribeTranslator Sub,
        ChannelSubscriptionMessageTranslator Resub
    ) Translators()
    {
        SubscriptionActPairing pairing = new(
            _clock,
            Window,
            new DetachedWork(NullLogger<DetachedWork>.Instance)
        );
        return (
            new ChannelSubscribeTranslator(_bus, _clock, pairing),
            new ChannelSubscriptionMessageTranslator(_bus, _clock, pairing)
        );
    }

    private EventSubNotification Notification(string type, string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        return new EventSubNotification
        {
            MessageId = Guid.NewGuid().ToString(),
            MessageTimestamp = _clock.GetUtcNow(),
            SubscriptionType = type,
            SubscriptionVersion = "1",
            SubscriptionId = "test-subscription",
            BroadcasterId = _tenant,
            TwitchBroadcasterUserId = "39863651",
            Event = doc.RootElement.Clone(),
        };
    }

    private EventSubNotification Subscribe(string userId, bool isGift = false) =>
        Notification(
            "channel.subscribe",
            $$"""
            {"user_id":"{{userId}}","user_login":"moehdev","user_name":"MoehDev","tier":"1000","is_gift":{{(
                isGift ? "true" : "false"
            )}}}
            """
        );

    private EventSubNotification ResubMessage(string userId) =>
        Notification(
            "channel.subscription.message",
            $$"""
            {"user_id":"{{userId}}","user_login":"moehdev","user_name":"MoehDev","tier":"1000",
             "message":{"text":"","emotes":null},"cumulative_months":3,"streak_months":0,"duration_months":1}
            """
        );

    [Fact]
    public async Task A_resub_right_after_the_sub_for_the_same_viewer_goes_out_once_as_the_resub()
    {
        (ChannelSubscribeTranslator sub, ChannelSubscriptionMessageTranslator resub) =
            Translators();

        await sub.TranslateAsync(Subscribe("852857507"));
        _clock.Advance(TimeSpan.FromSeconds(1));
        await resub.TranslateAsync(ResubMessage("852857507"));
        _clock.Advance(TimeSpan.FromSeconds(10));
        await Task.Delay(50);

        _bus.EventsOf<NewSubscriptionEvent>().Should().BeEmpty("the sub and the resub are one act");
        _bus.EventsOf<ResubscriptionEvent>()
            .Should()
            .ContainSingle()
            .Which.CumulativeMonths.Should()
            .Be(3);
    }

    [Fact]
    public async Task A_sub_with_no_resub_message_still_goes_out_after_the_window()
    {
        (ChannelSubscribeTranslator sub, ChannelSubscriptionMessageTranslator _) = Translators();

        await sub.TranslateAsync(Subscribe("852857507"));
        _bus.EventsOf<NewSubscriptionEvent>()
            .Should()
            .BeEmpty("it waits for a resub message first");

        _clock.Advance(Window);
        await WaitForAsync(() => _bus.EventsOf<NewSubscriptionEvent>().Any());

        _bus.EventsOf<NewSubscriptionEvent>()
            .Should()
            .ContainSingle()
            .Which.UserId.Should()
            .Be("852857507");
    }

    [Fact]
    public async Task A_resub_for_another_viewer_does_not_swallow_the_sub()
    {
        (ChannelSubscribeTranslator sub, ChannelSubscriptionMessageTranslator resub) =
            Translators();

        await sub.TranslateAsync(Subscribe("111"));
        await resub.TranslateAsync(ResubMessage("222"));
        _clock.Advance(Window);
        await WaitForAsync(() => _bus.EventsOf<NewSubscriptionEvent>().Any());

        _bus.EventsOf<NewSubscriptionEvent>()
            .Should()
            .ContainSingle()
            .Which.UserId.Should()
            .Be("111");
        _bus.EventsOf<ResubscriptionEvent>().Should().ContainSingle();
    }

    [Fact]
    public async Task A_gift_recipient_goes_out_at_once_and_is_never_held()
    {
        (ChannelSubscribeTranslator sub, ChannelSubscriptionMessageTranslator _) = Translators();

        await sub.TranslateAsync(Subscribe("333", isGift: true));

        _bus.EventsOf<NewSubscriptionEvent>()
            .Should()
            .ContainSingle()
            .Which.IsGift.Should()
            .BeTrue();
    }

    private static async Task WaitForAsync(Func<bool> done)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(5);
        while (!done() && DateTime.UtcNow < deadline)
            await Task.Delay(20);
    }
}
