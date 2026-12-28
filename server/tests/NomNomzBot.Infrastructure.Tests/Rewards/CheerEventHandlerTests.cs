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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Rewards.EventHandlers;
using NomNomzBot.Infrastructure.Tests.Chat;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;
using NSubstitute.Core;

namespace NomNomzBot.Infrastructure.Tests.Rewards;

/// <summary>
/// The cheer's <c>{message}</c> variable feeds chat templates and pipelines that speak it, so a viewer's cheermote
/// ("Cheer100") must never reach it: the old bot stripped cheermotes before speaking the message.
/// </summary>
public sealed class CheerEventHandlerTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000d504");

    private static async Task<Dictionary<string, string>> VariablesForAsync(
        string message,
        bool held = false,
        string? currency = null,
        string? amountDisplay = null,
        IReadOnlyList<string>? channelCheermotes = null,
        string platform = "twitch"
    )
    {
        IEventResponseExecutor executor = Substitute.For<IEventResponseExecutor>();
        IHeldTextService heldText = Substitute.For<IHeldTextService>();
        heldText
            .IsTextHeldAsync(
                Channel,
                "42",
                message,
                Arg.Any<CancellationToken>(),
                Arg.Any<DateTimeOffset?>()
            )
            .Returns(held);
        ICacheService cache = Substitute.For<ICacheService>();
        cache
            .GetAsync<IReadOnlyList<TwitchCheermote>>(
                ChatCheermoteCacheKeys.Channel(Channel),
                Arg.Any<CancellationToken>()
            )
            .Returns([.. (channelCheermotes ?? []).Select(Cheermote)]);
        ServiceProvider provider = new ServiceCollection()
            .AddSingleton<IApplicationDbContext>(AuthTestBuilder.NewContext())
            .AddSingleton(executor)
            .AddSingleton(heldText)
            .AddSingleton<ICheermoteResolver>(new ChatCheermoteResolver(ChatTestSets.Over(cache)))
            .BuildServiceProvider();
        CheerEventHandler handler = new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Substitute.For<IPipelineEngine>(),
            NullLogger<CheerEventHandler>.Instance
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = Channel,
                UserId = "42",
                UserDisplayName = "Bit_Baron",
                Bits = 100,
                Message = message,
                IsAnonymous = false,
                Currency = currency,
                AmountDisplay = amountDisplay,
                Provider = platform,
            }
        );

        ICall call = executor.ReceivedCalls().Single();
        return (Dictionary<string, string>)call.GetArguments()[4]!;
    }

    private static TwitchCheermote Cheermote(string prefix) =>
        new(prefix, [], "channel_custom", 1, DateTimeOffset.UnixEpoch, IsCharitable: false);

    [Fact]
    public async Task The_channels_own_cheer_emotes_from_Twitch_leave_only_the_words()
    {
        // Two own emotes: neither alone pays the unpaid 50 bits, so only the list from Twitch names them.
        Dictionary<string, string> variables = await VariablesForAsync(
            "Cheer50 stoneyHype25 nice run stoneyParty25",
            channelCheermotes: ["Cheer", "stoneyHype", "stoneyParty"]
        );

        variables["message"].Should().Be("nice run");
        variables["also_said"].Should().Be(" They also said: \"nice run\"");
    }

    [Theory]
    [InlineData(true, "", "")]
    [InlineData(false, "hello everyone", " They also said: \"hello everyone\"")]
    public async Task Cheer_response_variables_exclude_held_viewer_words(
        bool held,
        string expectedMessage,
        string expectedClause
    )
    {
        Dictionary<string, string> variables = await VariablesForAsync(
            "Cheer100 hello everyone",
            held
        );

        variables["message"].Should().Be(expectedMessage);
        variables["also_said"].Should().Be(expectedClause);
    }

    [Fact]
    public async Task The_message_variable_has_no_cheermotes_and_no_double_spaces()
    {
        Dictionary<string, string> variables = await VariablesForAsync(
            "Cheer100 great stream Cheer50 keep going uni1"
        );

        variables["message"].Should().Be("great stream keep going");
        variables["bits"].Should().Be("100");
        variables["user"].Should().Be("Bit_Baron");
    }

    [Fact]
    public async Task The_cheer_seeds_the_viewer_platform_and_the_bits_of_the_message()
    {
        Dictionary<string, string> variables = await VariablesForAsync("Cheer100 hi");

        variables["user.provider"].Should().Be("twitch");
        variables["user.bits"].Should().Be("100");
        variables["amount"].Should().Be("100 bits");
        variables["currency"].Should().BeEmpty();
    }

    [Theory]
    [InlineData("I love my PS5 Cheer100", "I love my PS5")]
    [InlineData("PS5 streamer100 hi", "PS5 hi")]
    public async Task A_cheer_keeps_its_normal_words_and_drops_only_what_paid(
        string message,
        string expected
    )
    {
        Dictionary<string, string> variables = await VariablesForAsync(message);

        variables["message"].Should().Be(expected);
    }

    [Fact]
    public async Task A_super_chat_names_the_money_it_carries()
    {
        Dictionary<string, string> variables = await VariablesForAsync(
            "great stream",
            currency: "EUR",
            amountDisplay: "€5.00"
        );

        variables["amount"].Should().Be("€5.00");
        variables["currency"].Should().Be("EUR");
        EventResponseToneCatalog
            .FirstInformative("channel.cheer")
            .Should()
            .Contain("{amount}", "the default line must thank for the money, not for zero bits");
    }

    [Fact]
    public async Task A_Kick_gift_is_counted_in_Kicks()
    {
        Dictionary<string, string> variables = await VariablesForAsync(
            "great stream",
            platform: "kick"
        );

        variables["amount"].Should().Be("100 Kicks");
    }

    [Fact]
    public async Task A_message_with_only_cheermotes_becomes_empty_so_nothing_is_spoken()
    {
        Dictionary<string, string> variables = await VariablesForAsync("Cheer100 Cheer100");

        variables["message"].Should().BeEmpty();
        variables["also_said"].Should().BeEmpty("an empty cheer message gives no quote");
    }

    [Fact]
    public async Task The_also_said_clause_quotes_the_message_without_its_cheermotes()
    {
        Dictionary<string, string> variables = await VariablesForAsync(
            "Cheer100 great stream Cheer50 keep going"
        );

        variables["also_said"].Should().Be(" They also said: \"great stream keep going\"");
    }
}
