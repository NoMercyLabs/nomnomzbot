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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.BackgroundServices;
using NomNomzBot.Infrastructure.Chat.EventHandlers;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Commands.Builtins;
using NomNomzBot.Infrastructure.Commands.FeatureAreas;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.Economy.EventHandlers;
using NomNomzBot.Infrastructure.Games;
using NomNomzBot.Infrastructure.Platform.RateLimiting;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Chat;
using NomNomzBot.Infrastructure.Tests.Commands.Builtins;
using NomNomzBot.Infrastructure.Tests.Games;
using NomNomzBot.Infrastructure.Tests.Seeding;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Economy;

/// <summary>
/// One streamer has one set of wallets. What a viewer earns, reads and bets in Kick chat is the wallet of the
/// streamer's main channel, and the answer goes to the Kick chat. Only the main channel has a currency here, so
/// a command that asks the Kick channel stays silent.
/// </summary>
public sealed class LinkedChannelPointsTests : IDisposable
{
    private const string TwitchId = "9001";
    private const string KickId = "k-77";

    private readonly MoneyHistoryFixture _money;
    private readonly Guid _viewer;
    private readonly List<(Guid Channel, string Text)> _sent = [];

    public LinkedChannelPointsTests()
    {
        IAgeConsentService consent = Substitute.For<IAgeConsentService>();
        consent
            .HasGrantedAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(true));
        IGameRandomizer losingRoll = Substitute.For<IGameRandomizer>();
        losingRoll.NextUnitInterval().Returns(0.9);
        _money = new(services =>
        {
            services.AddSingleton(consent);
            services.AddSingleton(losingRoll);
            services.AddSingleton(ShippedLiveGames.Catalog());
            services.AddSingleton<IBuiltinResponseComposer>(TestBuiltinComposer.Create());
            services.AddScoped<IGameService, GameService>();
            services.AddScoped<ICurrencyConfigService, CurrencyConfigService>();
            services.AddScoped<IEconomyLeaderboardService, EconomyLeaderboardService>();
            services.AddScoped<IFeatureAreaProbe, PointsFeatureProbe>();
            services.AddScoped<IFeatureAreaProbe, GamesFeatureProbe>();
            services.AddSingleton<ILogger<BuiltinFeatureGate>>(
                NullLogger<BuiltinFeatureGate>.Instance
            );
            services.AddScoped<IBuiltinFeatureGate, BuiltinFeatureGate>();
        });
        _money.EnableCurrency(startingBalance: 100);
        _money.AddLinkedKickChannel();
        _viewer = _money.AddViewer(TwitchId);
        // The viewer linked the Kick account to the Twitch account.
        _money.Db.UserIdentities.Add(
            new()
            {
                UserId = _viewer,
                Provider = AuthEnums.Platform.Kick,
                ProviderUserId = KickId,
                ProviderUsername = "kicker",
                LinkedAt = MoneyHistoryFixture.Now,
            }
        );
        _money.Db.SaveChanges();
    }

    public void Dispose() => _money.Dispose();

    [Theory]
    [InlineData("!points")]
    [InlineData("!balance")]
    public async Task The_balance_asked_in_Kick_chat_is_the_one_of_the_main_channel(string line)
    {
        await OpenMainWalletAsync();

        await TypeInKickAsync(line);

        _sent.Should().ContainSingle();
        _sent[0].Channel.Should().Be(MoneyHistoryFixture.KickChannel);
        _sent[0].Text.Should().Contain("100");
    }

    [Fact]
    public async Task The_leaderboard_asked_in_Kick_chat_ranks_the_wallets_of_the_main_channel()
    {
        await OpenMainWalletAsync();
        _money.Db.LeaderboardConfigs.Add(
            new()
            {
                BroadcasterId = MoneyHistoryFixture.Channel,
                Metric = "balance",
                Scope = "channel",
                Period = "all_time",
                IsPublic = true,
                TopN = 5,
            }
        );
        await _money.Db.SaveChangesAsync();

        await TypeInKickAsync("!leaderboard");

        _sent.Should().ContainSingle();
        _sent[0].Channel.Should().Be(MoneyHistoryFixture.KickChannel);
        _sent[0].Text.Should().Contain("100");
    }

    [Fact]
    public async Task A_bet_in_Kick_chat_moves_the_main_wallet_and_opens_no_Kick_wallet()
    {
        _money.Db.GameConfigs.Add(
            new()
            {
                BroadcasterId = MoneyHistoryFixture.Channel,
                GameType = "coinflip",
                Category = GameCategory.Minigame,
                IsEnabled = true,
                WinChancePercent = 50,
                PayoutMultiplier = 2,
                Permission = "Everyone",
            }
        );
        await _money.Db.SaveChangesAsync();
        await OpenMainWalletAsync();

        await TypeInKickAsync("!coinflip 40");

        _sent.Should().ContainSingle();
        _sent[0].Channel.Should().Be(MoneyHistoryFixture.KickChannel);
        _money.WalletOf(_viewer)!.Balance.Should().Be(60);
        (await KickWalletsAsync()).Should().Be(0);
    }

    [Fact]
    public async Task A_line_in_Kick_chat_earns_by_the_rule_and_in_the_wallet_of_the_main_channel()
    {
        _money.AddRule(EarningSource.ChatMessage, rate: 5);
        using IServiceScope scope = _money.Services.CreateScope();
        ChatEarningHandler handler = new(
            _money.Services.GetRequiredService<IServiceScopeFactory>(),
            scope.ServiceProvider.GetRequiredService<IUserService>(),
            KickRegistry()
        );

        await handler.HandleAsync(KickLine("hello"));

        _money.EarningsOf(_viewer).Should().ContainSingle().Which.Amount.Should().Be(5);
        _money.WalletOf(_viewer)!.Balance.Should().Be(105);
        (await KickWalletsAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Watch_time_on_Kick_is_paid_to_the_main_wallet()
    {
        _money.AddRule(EarningSource.WatchTime, rate: 10, windowSeconds: 600);
        await WatchHalfAnHourAsync(MoneyHistoryFixture.KickChannel, "kick-stream");

        await _money.RunWatchWorkerAsync();

        _money.EarningsOf(_viewer).Sum(entry => entry.Amount).Should().Be(30);
        _money.WalletOf(_viewer)!.Balance.Should().Be(130);
        (await KickWalletsAsync()).Should().Be(0);
    }

    [Fact]
    public async Task A_viewer_who_watches_on_both_platforms_at_once_is_paid_once_for_that_time()
    {
        _money.AddRule(EarningSource.WatchTime, rate: 10, windowSeconds: 600);
        await WatchHalfAnHourAsync(MoneyHistoryFixture.Channel, "twitch-stream");
        await WatchHalfAnHourAsync(MoneyHistoryFixture.KickChannel, "kick-stream");

        await _money.RunWatchWorkerAsync();

        _money.WalletOf(_viewer)!.Balance.Should().Be(130);
    }

    [Fact]
    public async Task Points_left_on_a_linked_channel_give_one_warning_with_their_number_and_stay()
    {
        Guid aloneOnKick = Guid.CreateVersion7();
        _money.AddOwnedChannel(aloneOnKick, AuthEnums.Platform.Kick, Guid.CreateVersion7());
        AddWallet(MoneyHistoryFixture.KickChannel, balance: 25);
        AddWallet(MoneyHistoryFixture.KickChannel, balance: 7);
        AddWallet(MoneyHistoryFixture.KickChannel, balance: 0);
        AddWallet(MoneyHistoryFixture.Channel, balance: 10);
        AddWallet(aloneOnKick, balance: 50);
        await _money.Db.SaveChangesAsync();
        ListLogger<LinkedChannelWalletCheckService> log = new();

        await new LinkedChannelWalletCheckService(
            _money.Services.GetRequiredService<IServiceScopeFactory>(),
            log
        ).RunOnceAsync(CancellationToken.None);

        (LogLevel Level, string Message) entry = log.Entries.Should().ContainSingle().Subject;
        entry.Level.Should().Be(LogLevel.Warning);
        entry.Message.Should().StartWith("2 wallets");
        long left = await _money
            .Db.CurrencyAccounts.AsNoTracking()
            .Where(wallet => wallet.BroadcasterId == MoneyHistoryFixture.KickChannel)
            .SumAsync(wallet => wallet.Balance);
        left.Should().Be(32);
    }

    private void AddWallet(Guid channel, long balance) =>
        _money.Db.CurrencyAccounts.Add(
            new()
            {
                BroadcasterId = channel,
                ViewerUserId = Guid.CreateVersion7(),
                ViewerTwitchUserId = string.Empty,
                Balance = balance,
            }
        );

    private async Task OpenMainWalletAsync()
    {
        using IServiceScope scope = _money.Services.CreateScope();
        await scope
            .ServiceProvider.GetRequiredService<ICurrencyAccountService>()
            .GetOrCreateAccountAsync(MoneyHistoryFixture.Channel, _viewer);
    }

    private Task<int> KickWalletsAsync() =>
        _money.Db.CurrencyAccounts.CountAsync(wallet =>
            wallet.BroadcasterId == MoneyHistoryFixture.KickChannel
        );

    private async Task WatchHalfAnHourAsync(Guid channel, string stream)
    {
        DateTime start = MoneyHistoryFixture.Now.AddMinutes(-30);
        _money.AddStream(stream, start, end: null, channel);
        _money.Db.WatchSessions.Add(
            new()
            {
                BroadcasterId = channel,
                ViewerProfileId = Guid.CreateVersion7(),
                ViewerUserId = _viewer,
                StreamId = stream,
                StartedAt = start,
                DurationSeconds = 1800,
                PresenceConfirmed = true,
            }
        );
        await _money.Db.SaveChangesAsync();
    }

    private static IChannelRegistry KickRegistry()
    {
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry
            .Get(MoneyHistoryFixture.KickChannel)
            .Returns(
                new ChannelContext
                {
                    BroadcasterId = MoneyHistoryFixture.KickChannel,
                    ConfigBroadcasterId = MoneyHistoryFixture.Channel,
                    TwitchChannelId = "kick-1",
                    ChannelName = "streamer",
                }
            );
        return registry;
    }

    private async Task TypeInKickAsync(string line)
    {
        using IServiceScope scope = _money.Services.CreateScope();
        IServiceProvider services = scope.ServiceProvider;
        List<IBuiltinCommand> commands =
        [
            ActivatorUtilities.CreateInstance<PointsBuiltin>(services),
            ActivatorUtilities.CreateInstance<BalanceBuiltin>(services),
            ActivatorUtilities.CreateInstance<LeaderboardBuiltin>(services),
            ActivatorUtilities.CreateInstance<CoinflipBuiltin>(services),
        ];
        IBuiltinCommandCatalog catalog = Substitute.For<IBuiltinCommandCatalog>();
        catalog
            .Get(Arg.Any<string>())
            .Returns(call => commands.Find(command => command.BuiltinKey == call.ArgAt<string>(0)));

        ChatMessageHandler handler = new(
            KickRegistry(),
            Substitute.For<IServiceScopeFactory>(),
            new CooldownManager(TimeProvider.System),
            TestReplyDispatcher.Over(RecordingChat()),
            Substitute.For<IPipelineEngine>(),
            catalog,
            Substitute.For<ITemplateResolver>(),
            Substitute.For<IEventBus>(),
            new LiveGameSessionRegistry(),
            TimeProvider.System,
            new OutboundSanctionAccessor(),
            TestBuiltinComposer.Create(),
            NullLogger<ChatMessageHandler>.Instance,
            featureGate: services.GetRequiredService<IBuiltinFeatureGate>()
        );
        await handler.HandleAsync(KickLine(line), CancellationToken.None);
    }

    private IInboundOriginChatSender RecordingChat()
    {
        IInboundOriginChatSender chat = Substitute.For<IInboundOriginChatSender>();
        chat.SendReplyAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                _sent.Add((call.ArgAt<Guid>(0), call.ArgAt<string>(3)));
                return Task.FromResult(Result.Success());
            });
        chat.SendMessageAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                _sent.Add((call.ArgAt<Guid>(0), call.ArgAt<string>(2)));
                return Task.FromResult(Result.Success());
            });
        return chat;
    }

    private static ChatMessageReceivedEvent KickLine(string text) =>
        new()
        {
            BroadcasterId = MoneyHistoryFixture.KickChannel,
            Provider = AuthEnums.Platform.Kick,
            MessageId = "kick-line-1",
            TwitchBroadcasterId = "kick-1",
            UserId = KickId,
            UserDisplayName = "Kicker",
            UserLogin = "kicker",
            Message = text,
            Fragments = [],
            Badges = [],
            IsSubscriber = false,
            IsVip = false,
            IsModerator = false,
            IsBroadcaster = false,
        };
}
