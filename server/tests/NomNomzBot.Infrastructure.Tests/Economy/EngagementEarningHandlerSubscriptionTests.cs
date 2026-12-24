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
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Infrastructure.Economy.EventHandlers;

namespace NomNomzBot.Infrastructure.Tests.Economy;

/// <summary>
/// A resub pays the subscriber the Subscription rule; a gift batch pays the gifter the GiftSubscription rule
/// once per gifted sub. The recipients and an anonymous gifter get nothing. Each pays once per event.
/// </summary>
public sealed class EngagementEarningHandlerSubscriptionTests
{
    private static readonly Guid Subscriber = Guid.Parse("0192a000-0000-7000-8000-0000000000e3");
    private static readonly Guid Gifter = Guid.Parse("0192a000-0000-7000-8000-0000000000e4");
    private static readonly Guid Recipient = Guid.Parse("0192a000-0000-7000-8000-0000000000e5");

    private static TEventHandler HandlerOf<TEventHandler>(EarningLedgerFixture ledger)
        where TEventHandler : class
    {
        object handler = new EngagementEarningHandler(ledger.Earning, ledger.Users);
        return (TEventHandler)handler;
    }

    private static GiftSubscriptionEvent Gift(bool isAnonymous) =>
        new()
        {
            BroadcasterId = EarningLedgerFixture.Channel,
            GifterUserId = isAnonymous ? "" : "2222",
            GifterDisplayName = isAnonymous ? "" : "Gifter",
            GifterLogin = isAnonymous ? null : "gifter",
            Tier = "1000",
            GiftCount = 3,
            IsAnonymous = isAnonymous,
            Recipients = [new("3333", "Recipient")],
        };

    [Fact]
    public async Task A_resub_pays_the_subscriber_once()
    {
        using EarningLedgerFixture ledger = new();
        ledger.AddRule(EarningSource.Subscription, rate: 100);
        ledger.KnowViewer("1111", Subscriber);
        ResubscriptionEvent resub = new()
        {
            BroadcasterId = EarningLedgerFixture.Channel,
            UserId = "1111",
            UserDisplayName = "Subscriber",
            UserLogin = "subscriber",
            Tier = "1000",
            CumulativeMonths = 7,
            StreakMonths = 3,
        };
        IEventHandler<ResubscriptionEvent> handler = HandlerOf<IEventHandler<ResubscriptionEvent>>(
            ledger
        );

        await handler.HandleAsync(resub);
        await handler.HandleAsync(resub);

        CurrencyLedgerEntry entry = ledger
            .EarningsOf(Subscriber)
            .Should()
            .ContainSingle("the same resub delivered twice pays once")
            .Subject;
        entry.Amount.Should().Be(100);
        entry.EventId.Should().Be(resub.EventId);
    }

    [Fact]
    public async Task A_gift_batch_pays_the_gifter_per_gift_and_not_the_recipient()
    {
        using EarningLedgerFixture ledger = new();
        ledger.AddRule(EarningSource.GiftSubscription, rate: 200);
        ledger.KnowViewer("2222", Gifter);
        ledger.KnowViewer("3333", Recipient);
        GiftSubscriptionEvent gift = Gift(isAnonymous: false);
        IEventHandler<GiftSubscriptionEvent> handler = HandlerOf<
            IEventHandler<GiftSubscriptionEvent>
        >(ledger);

        await handler.HandleAsync(gift);
        await handler.HandleAsync(gift);

        CurrencyLedgerEntry entry = ledger
            .EarningsOf(Gifter)
            .Should()
            .ContainSingle("the same gift batch delivered twice pays once")
            .Subject;
        entry.Amount.Should().Be(600, "rate 200 x 3 gifted subs");
        ledger.EarningsOf(Recipient).Should().BeEmpty("the recipient of a gift is not paid");
    }

    [Fact]
    public async Task An_anonymous_gift_pays_nobody()
    {
        using EarningLedgerFixture ledger = new();
        ledger.AddRule(EarningSource.GiftSubscription, rate: 200);
        ledger.KnowViewer("3333", Recipient);

        await HandlerOf<IEventHandler<GiftSubscriptionEvent>>(ledger)
            .HandleAsync(Gift(isAnonymous: true));

        ledger.Db.CurrencyLedgerEntries.Should().BeEmpty("an anonymous gifter is nobody to pay");
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 100)]
    public async Task A_new_subscription_pays_only_the_viewer_who_paid_for_it(
        bool isGift,
        long expected
    )
    {
        using EarningLedgerFixture ledger = new();
        ledger.AddRule(EarningSource.Subscription, rate: 100);
        ledger.KnowViewer("1111", Subscriber);

        await HandlerOf<IEventHandler<NewSubscriptionEvent>>(ledger)
            .HandleAsync(
                new()
                {
                    BroadcasterId = EarningLedgerFixture.Channel,
                    UserId = "1111",
                    UserDisplayName = "Subscriber",
                    Tier = "1000",
                    IsGift = isGift,
                }
            );

        ledger.EarningsOf(Subscriber).Sum(entry => entry.Amount).Should().Be(expected);
    }

    [Theory]
    [InlineData("power_up", 500)]
    [InlineData("cheer", 0)]
    public async Task Bits_spent_on_a_power_up_pay_on_the_cheer_rule(string type, long expected)
    {
        using EarningLedgerFixture ledger = new();
        ledger.AddRule(EarningSource.Cheer, rate: 5);
        ledger.KnowViewer("1111", Subscriber);

        await HandlerOf<IEventHandler<BitsUsedEvent>>(ledger)
            .HandleAsync(
                new()
                {
                    BroadcasterId = EarningLedgerFixture.Channel,
                    UserId = "1111",
                    UserDisplayName = "Subscriber",
                    UserLogin = "subscriber",
                    Bits = 100,
                    Type = type,
                }
            );

        ledger
            .EarningsOf(Subscriber)
            .Sum(entry => entry.Amount)
            .Should()
            .Be(expected, "the bits of a cheer are already paid by the cheer event");
    }
}
