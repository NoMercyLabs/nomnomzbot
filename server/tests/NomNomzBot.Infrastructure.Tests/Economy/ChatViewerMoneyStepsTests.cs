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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.Economy.PipelineActions;
using NomNomzBot.Infrastructure.Tests.Games;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Economy;

/// <summary>
/// The money and game steps of a run that a chat message started: the run carries the platform's user id, and
/// each step must move the points of the viewer behind it, on the real ledger.
/// </summary>
public sealed class ChatViewerMoneyStepsTests : IDisposable
{
    private const string ChatterId = "9001";

    private readonly MoneyHistoryFixture _money;
    private readonly Guid _viewer;

    public ChatViewerMoneyStepsTests()
    {
        IRoleResolver roles = Substitute.For<IRoleResolver>();
        roles
            .ResolveEffectiveLevelAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(0));
        IGameRandomizer winningRoll = Substitute.For<IGameRandomizer>();
        winningRoll.NextUnitInterval().Returns(0.1);

        _money = new(services =>
        {
            services.AddSingleton(roles);
            services.AddSingleton(winningRoll);
            services.AddSingleton(Substitute.For<IAgeConsentService>());
            services.AddSingleton(ShippedLiveGames.Catalog());
            services.AddScoped<ISavingsJarService, SavingsJarService>();
            services.AddScoped<IGameService, GameService>();
        });
        _money.EnableCurrency(startingBalance: 100);
        _viewer = _money.AddViewer(ChatterId);
    }

    public void Dispose() => _money.Dispose();

    [Fact]
    public async Task Grant_currency_pays_the_chatter()
    {
        ActionResult result = await RunFromChatAsync<GrantCurrencyAction>(("amount", 50));

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        _money.WalletOf(_viewer)!.Balance.Should().Be(150);
    }

    [Fact]
    public async Task Deduct_currency_takes_from_the_chatter()
    {
        ActionResult result = await RunFromChatAsync<DeductCurrencyAction>(("amount", 30));

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        _money.WalletOf(_viewer)!.Balance.Should().Be(70);
    }

    [Fact]
    public async Task Check_balance_reads_the_wallet_of_the_chatter()
    {
        await RunFromChatAsync<GrantCurrencyAction>(("amount", 50));

        ActionResult result = await RunFromChatAsync<CheckBalanceAction>(("min", 150));

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        result.Output.Should().Be("150");
    }

    [Fact]
    public async Task Jar_contribute_moves_points_of_the_chatter_into_the_jar()
    {
        SavingsJar jar = new()
        {
            OwnerBroadcasterId = MoneyHistoryFixture.Channel,
            Name = "Pizza",
            IsOpen = true,
        };
        _money.Db.SavingsJars.Add(jar);
        _money.Db.SavingsJarMemberships.Add(
            new()
            {
                JarId = jar.Id,
                MemberBroadcasterId = MoneyHistoryFixture.Channel,
                Role = JarRole.Owner,
                Status = JarMembershipStatus.Accepted,
            }
        );
        await _money.Db.SaveChangesAsync();

        ActionResult result = await RunFromChatAsync<JarContributeAction>(
            ("jar_id", jar.Id.ToString()),
            ("amount", 25)
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        _money.WalletOf(_viewer)!.Balance.Should().Be(75);
        (await _money.Db.SavingsJars.AsNoTracking().SingleAsync()).Balance.Should().Be(25);
    }

    [Fact]
    public async Task Play_game_bets_and_pays_the_points_of_the_chatter()
    {
        _money.Db.GameConfigs.Add(
            new()
            {
                BroadcasterId = MoneyHistoryFixture.Channel,
                GameType = "coinflip",
                Category = GameCategory.Gambling,
                IsEnabled = true,
                WinChancePercent = 50,
                PayoutMultiplier = 2,
                Permission = "Everyone",
            }
        );
        await _money.Db.SaveChangesAsync();

        ActionResult result = await RunFromChatAsync<PlayGameAction>(
            ("game_type", "coinflip"),
            ("bet", 20)
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        _money.WalletOf(_viewer)!.Balance.Should().Be(120, "100 - 20 + 40");
        (await _money.Db.GamePlays.AsNoTracking().SingleAsync()).PlayerUserId.Should().Be(_viewer);
    }

    [Fact]
    public async Task A_run_without_a_person_moves_no_points()
    {
        ActionResult result = await RunAsync<GrantCurrencyAction>("", ("amount", 50));

        result.Succeeded.Should().BeFalse();
        (await _money.Db.CurrencyLedgerEntries.AnyAsync()).Should().BeFalse();
    }

    private Task<ActionResult> RunFromChatAsync<TAction>(
        params (string Key, object Value)[] parameters
    )
        where TAction : ICommandAction => RunAsync<TAction>(ChatterId, parameters);

    private async Task<ActionResult> RunAsync<TAction>(
        string triggeredBy,
        params (string Key, object Value)[] parameters
    )
        where TAction : ICommandAction
    {
        using IServiceScope scope = _money.Services.CreateScope();
        TAction action = ActivatorUtilities.CreateInstance<TAction>(scope.ServiceProvider);
        PipelineExecutionContext run = new()
        {
            BroadcasterId = MoneyHistoryFixture.Channel,
            TriggeredByUserId = triggeredBy,
            TriggeredByDisplayName = $"viewer{ChatterId}",
            TriggeredByPlatform = AuthEnums.Platform.Twitch,
            MessageId = "m1",
            RawMessage = "!step",
        };

        return await action.ExecuteAsync(
            run,
            new()
            {
                Type = action.ActionType,
                Parameters = parameters.ToDictionary(
                    parameter => parameter.Key,
                    parameter => JsonSerializer.SerializeToElement(parameter.Value)
                ),
            }
        );
    }
}
