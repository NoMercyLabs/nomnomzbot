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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Games.Dtos;
using NomNomzBot.Application.Games.Services;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.Games;
using NomNomzBot.Infrastructure.Games.EventHandlers;
using NomNomzBot.Infrastructure.Tests.Commands.Builtins;
using NomNomzBot.Infrastructure.Tests.Games;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Economy;

/// <summary>
/// A streamer has one live round for all chats: whoever joins from Kick plays in the round of the main channel,
/// with the wallet of the main channel, and is answered in Kick chat.
/// </summary>
public sealed class LinkedChannelLiveGameTests : IDisposable
{
    private const string TwitchId = "9001";
    private const string KickId = "k-77";

    private readonly MoneyHistoryFixture _money;
    private readonly Guid _linkedViewer;
    private readonly List<(Guid Channel, string Text)> _sent = [];

    public LinkedChannelLiveGameTests()
    {
        IGameRandomizer firstEntrantWins = Substitute.For<IGameRandomizer>();
        firstEntrantWins.NextUnitInterval().Returns(0);
        IRoleResolver roles = Substitute.For<IRoleResolver>();
        roles
            .ResolveEffectiveLevelAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(0));
        ILiveGameStartGate overlayOnStream = Substitute.For<ILiveGameStartGate>();
        overlayOnStream
            .CheckAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        _money = new(services =>
        {
            services.AddSingleton(firstEntrantWins);
            services.AddSingleton(roles);
            services.AddSingleton(overlayOnStream);
            services.AddSingleton(RecordingChat());
            services.AddSingleton(Substitute.For<IAgeConsentService>());
            services.AddSingleton(Substitute.For<IWidgetEventNotifier>());
            services.AddSingleton(Substitute.For<ILiveGameOverlayResolver>());
            services.AddSingleton(ShippedLiveGames.Catalog());
            services.AddSingleton<IBuiltinResponseComposer>(TestBuiltinComposer.Create());
            services.AddSingleton<LiveGameSessionRegistry>();
            services.AddSingleton<LiveGameFrameStore>();
            services.AddSingleton<ILogger<LiveGameAnnouncer>>(
                NullLogger<LiveGameAnnouncer>.Instance
            );
            services.AddSingleton<ILogger<LiveGameEngine>>(NullLogger<LiveGameEngine>.Instance);
            services.AddScoped<IGameService, GameService>();
            services.AddScoped<ILiveGameAnnouncer, LiveGameAnnouncer>();
            services.AddScoped<LiveGameEngine>();
        });
        _money.EnableCurrency(startingBalance: 100);
        _money.AddLinkedKickChannel();
        _linkedViewer = _money.AddViewer(TwitchId);
        // The viewer linked the Kick account to the Twitch account.
        _money.Db.UserIdentities.Add(
            new()
            {
                UserId = _linkedViewer,
                Provider = AuthEnums.Platform.Kick,
                ProviderUserId = KickId,
                ProviderUsername = "kicker",
                LinkedAt = MoneyHistoryFixture.Now,
            }
        );
        _money.Db.GameConfigs.Add(
            new()
            {
                BroadcasterId = MoneyHistoryFixture.Channel,
                GameType = "raffle",
                Category = GameCategory.Minigame,
                IsEnabled = true,
                MinBet = 10,
                MaxBet = 500,
                Permission = "Everyone",
            }
        );
        _money.Db.SaveChanges();
    }

    public void Dispose() => _money.Dispose();

    [Fact]
    public async Task A_person_who_joins_from_two_chats_pays_once_and_wins_in_the_main_wallet()
    {
        Guid other = _money.AddViewer("9002", "Other");
        await StartAsync(MoneyHistoryFixture.Channel);
        _sent.Clear();

        await TypeInKickAsync(KickId, "Kicker", "!raffle 40");
        await TypeInTwitchAsync(TwitchId, "Kicker", "!raffle 40");
        _money.WalletOf(_linkedViewer)!.Balance.Should().Be(60);
        await TypeInTwitchAsync("9002", "Other", "!raffle 10");
        await CloseLobbyAsync();

        GameSession round = await _money.Db.GameSessions.AsNoTracking().SingleAsync();
        round.BroadcasterId.Should().Be(MoneyHistoryFixture.Channel);
        round.Status.Should().Be(GameSessionStatus.Settled);
        round.ParticipantCount.Should().Be(2);
        _money.WalletOf(_linkedViewer)!.Balance.Should().Be(110, "the pot of 50 went to them");
        _money.WalletOf(other)!.Balance.Should().Be(90);
        (await KickWalletsAsync()).Should().Be(0);
        _sent
            .Select(line => line.Channel)
            .Should()
            .BeEquivalentTo([MoneyHistoryFixture.Channel, MoneyHistoryFixture.KickChannel]);
        _sent.Should().OnlyContain(line => line.Text.Contains("Kicker"));
    }

    [Fact]
    public async Task The_same_name_on_Kick_and_Twitch_without_a_link_is_two_players()
    {
        Guid sam = _money.AddViewer("9003", "Sam");
        await StartAsync(MoneyHistoryFixture.Channel);

        await TypeInTwitchAsync("9003", "Sam", "!raffle 10");
        await TypeInKickAsync("k-sam", "Sam", "!raffle 30");

        List<CurrencyAccount> wallets = await _money
            .Db.CurrencyAccounts.AsNoTracking()
            .Where(wallet => wallet.BroadcasterId == MoneyHistoryFixture.Channel)
            .ToListAsync();
        wallets.Select(wallet => wallet.Balance).Should().BeEquivalentTo([90L, 70L]);
        _money.WalletOf(sam)!.Balance.Should().Be(90);
        (await _money.Db.GameSessions.AsNoTracking().SingleAsync()).ParticipantCount.Should().Be(2);
    }

    [Fact]
    public async Task A_refused_join_from_Kick_is_answered_in_Kick_chat_only()
    {
        await StartAsync(MoneyHistoryFixture.Channel);
        _sent.Clear();

        await TypeInKickAsync(KickId, "Kicker", "!raffle 400");

        (Guid Channel, string Text) answer = _sent.Should().ContainSingle().Subject;
        answer.Channel.Should().Be(MoneyHistoryFixture.KickChannel);
        answer.Text.Should().StartWith("@Kicker you can't join");
        (await _money.Db.GameSessions.AsNoTracking().SingleAsync()).ParticipantCount.Should().Be(0);
    }

    [Fact]
    public async Task A_round_started_and_canceled_from_Kick_is_the_round_of_the_main_channel()
    {
        GameSessionDto started = await StartAsync(MoneyHistoryFixture.KickChannel);

        (Guid Channel, string Text) opened = _sent.Should().ContainSingle().Subject;
        opened.Channel.Should().Be(MoneyHistoryFixture.KickChannel);
        await TypeInTwitchAsync(TwitchId, "Kicker", "!raffle 40");
        _money.WalletOf(_linkedViewer)!.Balance.Should().Be(60);

        using IServiceScope scope = _money.Services.CreateScope();
        LiveGameEngine engine = scope.ServiceProvider.GetRequiredService<LiveGameEngine>();
        Result canceled = await engine.CancelAsync(MoneyHistoryFixture.KickChannel, started.Id);

        canceled.IsSuccess.Should().BeTrue(canceled.ErrorMessage);
        GameSession round = await _money.Db.GameSessions.AsNoTracking().SingleAsync();
        round.BroadcasterId.Should().Be(MoneyHistoryFixture.Channel);
        round.Status.Should().Be(GameSessionStatus.Cancelled);
        _money.WalletOf(_linkedViewer)!.Balance.Should().Be(100);
        (await KickWalletsAsync()).Should().Be(0);
    }

    private async Task<GameSessionDto> StartAsync(Guid channel)
    {
        using IServiceScope scope = _money.Services.CreateScope();
        Result<GameSessionDto> started = await scope
            .ServiceProvider.GetRequiredService<LiveGameEngine>()
            .StartAsync(channel, new("raffle", StartedByUserId: null));
        started.IsSuccess.Should().BeTrue(started.ErrorMessage);
        return started.Value;
    }

    private async Task CloseLobbyAsync()
    {
        _money.Clock.Advance(TimeSpan.FromSeconds(91));
        using IServiceScope scope = _money.Services.CreateScope();
        await scope
            .ServiceProvider.GetRequiredService<LiveGameEngine>()
            .AdvanceClockAsync(MoneyHistoryFixture.Channel);
    }

    private Task<int> KickWalletsAsync() =>
        _money.Db.CurrencyAccounts.CountAsync(wallet =>
            wallet.BroadcasterId == MoneyHistoryFixture.KickChannel
        );

    private Task TypeInKickAsync(string userId, string name, string text) =>
        TypeAsync(MoneyHistoryFixture.KickChannel, AuthEnums.Platform.Kick, userId, name, text);

    private Task TypeInTwitchAsync(string userId, string name, string text) =>
        TypeAsync(MoneyHistoryFixture.Channel, AuthEnums.Platform.Twitch, userId, name, text);

    private async Task TypeAsync(
        Guid channel,
        string platform,
        string userId,
        string name,
        string text
    )
    {
        using IServiceScope scope = _money.Services.CreateScope();
        LiveGameInputListener listener = ActivatorUtilities.CreateInstance<LiveGameInputListener>(
            scope.ServiceProvider
        );
        await listener.HandleAsync(
            new ChatMessageReceivedEvent
            {
                BroadcasterId = channel,
                Provider = platform,
                MessageId = Guid.CreateVersion7().ToString(),
                TwitchBroadcasterId = channel.ToString(),
                UserId = userId,
                UserDisplayName = name,
                UserLogin = name.ToLowerInvariant(),
                Message = text,
                Fragments = [],
                Badges = [],
                IsSubscriber = false,
                IsVip = false,
                IsModerator = false,
                IsBroadcaster = false,
            }
        );
    }

    private IChatProvider RecordingChat()
    {
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _sent.Add((call.ArgAt<Guid>(0), call.ArgAt<string>(1)));
                return Task.FromResult(true);
            });
        return chat;
    }
}
