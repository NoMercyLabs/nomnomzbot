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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Economy.Events;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Games;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Economy;

/// <summary>A play takes the bet, pays the win and writes the play together or not at all.</summary>
public sealed class PlayGameInOneStepTests : IDisposable
{
    private const double WinningRoll = 0.1;
    private const double LosingRoll = 0.9;

    private readonly IGameRandomizer _randomizer = Substitute.For<IGameRandomizer>();
    private readonly MoneyHistoryFixture _money;
    private readonly Guid _viewer;

    public PlayGameInOneStepTests()
    {
        _money = new(services =>
        {
            services.AddSingleton(Substitute.For<IAgeConsentService>());
            services.AddSingleton(_randomizer);
            services.AddSingleton(ShippedLiveGames.Catalog());
            services.AddScoped<IGameService, GameService>();
        });
        _money.EnableCurrency(startingBalance: 100);
        _viewer = _money.AddViewer("9001");
    }

    public void Dispose() => _money.Dispose();

    [Theory]
    [InlineData(WinningRoll)]
    [InlineData(LosingRoll)]
    public async Task A_play_row_that_cannot_be_written_leaves_the_points(double roll)
    {
        _randomizer.NextUnitInterval().Returns(roll);
        Guid game = await AddGameAsync();
        await OpenWalletAsync();
        await _money.Db.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER refuse BEFORE INSERT ON GamePlays BEGIN SELECT RAISE(ABORT, 'stopped'); END;"
        );
        _money.Bus.Published.Clear();

        Func<Task> play = () => PlayAsync(game);
        await play.Should().ThrowAsync<DbUpdateException>();

        await ShouldHaveMovedNothingAsync();
    }

    [Fact]
    public async Task A_win_that_can_be_neither_paid_nor_returned_leaves_the_points()
    {
        Guid game = await AddGameAsync();
        await OpenWalletAsync();
        using IServiceScope scope = _money.Services.CreateScope();
        AppDbContext database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // Without its currency settings the ledger refuses the win and also the returned bet.
        _randomizer
            .NextUnitInterval()
            .Returns(_ =>
            {
                database.CurrencyConfigs.ExecuteDelete();
                database.ChangeTracker.Clear();
                return WinningRoll;
            });
        _money.Bus.Published.Clear();

        Result<GamePlayResultDto> played = await scope
            .ServiceProvider.GetRequiredService<IGameService>()
            .PlayAsync(MoneyHistoryFixture.Channel, new(game, _viewer, 20, 0));

        played.ErrorCode.Should().Be("PAYOUT_FAILED");
        await ShouldHaveMovedNothingAsync();
    }

    [Fact]
    public async Task A_win_moves_the_points_writes_the_play_and_tells_it_once()
    {
        _randomizer.NextUnitInterval().Returns(WinningRoll);
        Guid game = await AddGameAsync();
        await OpenWalletAsync();
        _money.Bus.Published.Clear();

        Result<GamePlayResultDto> played = await PlayAsync(game);

        played.Value.BalanceAfter.Should().Be(120, "100 - 20 + 40");
        _money.WalletOf(_viewer)!.Balance.Should().Be(120);
        GamePlay row = await _money.Db.GamePlays.AsNoTracking().SingleAsync();
        row.Outcome.Should().Be(GameOutcome.Win);
        row.PayoutAmount.Should().Be(40);
        row.NetResult.Should().Be(20);
        List<CurrencyLedgerEntry> entries = await GameEntriesAsync();
        entries.Select(entry => entry.Amount).Should().Equal(-20, 40);
        row.BetLedgerEntryId.Should().Be(entries[0].Id);
        row.PayoutLedgerEntryId.Should().Be(entries[1].Id);
        _money.Bus.Published.OfType<CurrencyDebitedEvent>().Should().ContainSingle();
        _money.Bus.Published.OfType<CurrencyCreditedEvent>().Should().ContainSingle();
        _money.Bus.Published.OfType<GamePlayedEvent>().Should().ContainSingle();
    }

    private async Task ShouldHaveMovedNothingAsync()
    {
        _money.WalletOf(_viewer)!.Balance.Should().Be(100);
        (await GameEntriesAsync()).Should().BeEmpty();
        (await _money.Db.GamePlays.CountAsync()).Should().Be(0);
        _money.Bus.Published.Should().BeEmpty();
    }

    private Task<List<CurrencyLedgerEntry>> GameEntriesAsync() =>
        _money
            .Db.CurrencyLedgerEntries.AsNoTracking()
            .Where(entry => entry.SourceType == CurrencyLedgerSourceType.GameConfig)
            .OrderBy(entry => entry.TenantPosition)
            .ToListAsync();

    private async Task<Result<GamePlayResultDto>> PlayAsync(Guid game)
    {
        using IServiceScope scope = _money.Services.CreateScope();
        return await scope
            .ServiceProvider.GetRequiredService<IGameService>()
            .PlayAsync(MoneyHistoryFixture.Channel, new(game, _viewer, 20, 0));
    }

    private async Task OpenWalletAsync()
    {
        using IServiceScope scope = _money.Services.CreateScope();
        await scope
            .ServiceProvider.GetRequiredService<ICurrencyAccountService>()
            .GetOrCreateAccountAsync(MoneyHistoryFixture.Channel, _viewer);
    }

    private async Task<Guid> AddGameAsync()
    {
        GameConfig game = new()
        {
            BroadcasterId = MoneyHistoryFixture.Channel,
            GameType = "coinflip",
            Category = GameCategory.Minigame,
            IsEnabled = true,
            WinChancePercent = 50,
            PayoutMultiplier = 2,
            Permission = "Everyone",
        };
        _money.Db.GameConfigs.Add(game);
        await _money.Db.SaveChangesAsync();
        return game.Id;
    }
}
