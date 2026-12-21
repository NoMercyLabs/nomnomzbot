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
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Economy.EventHandlers;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Economy;

/// <summary>
/// A chat-earning rule with a minimum role stores a rung of the shared role ladder. A chatter with that
/// role must earn; a chatter below it must not. The ledger is the proof.
/// </summary>
public sealed class ChatEarningHandlerTests
{
    private static readonly Guid Viewer = Guid.Parse("0192a000-0000-7000-8000-0000000000e2");

    private static ChatMessageReceivedEvent Line(
        bool isModerator = false,
        bool isVip = false,
        bool isSubscriber = false
    ) =>
        new()
        {
            BroadcasterId = EarningLedgerFixture.Channel,
            MessageId = Guid.CreateVersion7().ToString(),
            TwitchBroadcasterId = "broadcaster-99",
            UserId = "4321",
            UserDisplayName = "Chatter",
            UserLogin = "chatter",
            Message = "hello",
            Fragments = [],
            Badges = [],
            IsSubscriber = isSubscriber,
            IsVip = isVip,
            IsModerator = isModerator,
            IsBroadcaster = false,
        };

    private static ChatEarningHandler Handler(EarningLedgerFixture ledger)
    {
        ledger.KnowViewer("4321", Viewer);
        IServiceScopeFactory scopes = new ServiceCollection()
            .AddSingleton<ICurrencyEarningService>(ledger.Earning)
            .BuildServiceProvider()
            .GetRequiredService<IServiceScopeFactory>();
        return new(scopes, ledger.Users, Substitute.For<IChannelRegistry>());
    }

    [Theory]
    [InlineData(PermissionLevel.Moderator, true, false, false)]
    [InlineData(PermissionLevel.Vip, false, true, false)]
    [InlineData(PermissionLevel.Subscriber, false, false, true)]
    public async Task A_rule_for_a_role_pays_a_chatter_with_that_role(
        PermissionLevel ruleRole,
        bool isModerator,
        bool isVip,
        bool isSubscriber
    )
    {
        using EarningLedgerFixture ledger = new();
        ledger.AddRule(EarningSource.ChatMessage, rate: 3, ruleRole.ToLevelValue());

        await Handler(ledger).HandleAsync(Line(isModerator, isVip, isSubscriber));

        CurrencyLedgerEntry entry = ledger.EarningsOf(Viewer).Should().ContainSingle().Subject;
        entry.Amount.Should().Be(3);
        entry.BroadcasterId.Should().Be(EarningLedgerFixture.Channel);
    }

    [Fact]
    public async Task A_rule_for_moderators_does_not_pay_a_vip()
    {
        using EarningLedgerFixture ledger = new();
        ledger.AddRule(
            EarningSource.ChatMessage,
            rate: 3,
            PermissionLevel.Moderator.ToLevelValue()
        );

        await Handler(ledger).HandleAsync(Line(isVip: true));

        ledger.EarningsOf(Viewer).Should().BeEmpty("a VIP is below the moderator rung");
    }
}
