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
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Economy.Events;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.Tests.Games;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Economy;

/// <summary>
/// The end of a live game pays a winner and writes the play together or not at all, so an end that runs again
/// after a stop, or next to another end, pays every winner once.
/// </summary>
public sealed class LiveGameEndInOneStepTests : IDisposable
{
    private static readonly Guid Session = Guid.Parse("0192a000-0000-7000-8000-0000000000d1");
    private static readonly Guid Game = Guid.Parse("0192a000-0000-7000-8000-0000000000d2");

    private readonly HookedClock _clock = new();
    private readonly MoneyHistoryFixture _money;
    private readonly Guid _first;
    private readonly Guid _second;

    public LiveGameEndInOneStepTests()
    {
        _money = new(services =>
        {
            services.AddSingleton<TimeProvider>(_clock);
            services.AddSingleton(Substitute.For<IAgeConsentService>());
            services.AddSingleton(Substitute.For<IGameRandomizer>());
            services.AddSingleton(ShippedLiveGames.Catalog());
            services.AddScoped<IGameService, GameService>();
        });
        _money.EnableCurrency(startingBalance: 100);
        _first = _money.AddViewer("9001");
        _second = _money.AddViewer("9002");
    }

    public void Dispose() => _money.Dispose();

    [Fact]
    public async Task An_end_that_stops_halfway_and_runs_again_pays_every_winner_once()
    {
        await OpenWalletAsync(_first);
        await OpenWalletAsync(_second);
        await _money.Db.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER refuse BEFORE INSERT ON GamePlays WHEN (SELECT COUNT(*) FROM GamePlays) > 0 "
                + "BEGIN SELECT RAISE(ABORT, 'stopped'); END;"
        );
        _money.Bus.Published.Clear();

        Func<Task> stopped = EndAsync;
        await stopped.Should().ThrowAsync<DbUpdateException>();

        _money.WalletOf(_first)!.Balance.Should().Be(150);
        _money.WalletOf(_second)!.Balance.Should().Be(100, "the play row was not written");
        _money.Bus.Published.OfType<CurrencyCreditedEvent>().Should().ContainSingle();
        _money.Bus.Published.OfType<GamePlayedEvent>().Should().ContainSingle();

        await _money.Db.Database.ExecuteSqlRawAsync("DROP TRIGGER refuse;");
        Result<LiveGameSettlementResult> again = await EndAsync();

        again.Value.Should().Be(new LiveGameSettlementResult(1, 1, 50));
        await ShouldHavePaidBothOnceAsync();
    }

    [Fact]
    public async Task Two_ends_of_the_same_game_at_once_pay_every_winner_once()
    {
        Result<LiveGameSettlementResult>? other = null;
        // The clock is read after the first end looked up who is paid and before it pays anyone.
        _clock.OnNextRead = () => other = EndAsync().GetAwaiter().GetResult();

        Result<LiveGameSettlementResult> late = await EndAsync();

        other!.Value.Should().Be(new LiveGameSettlementResult(2, 2, 100));
        late.Value.Should().Be(new LiveGameSettlementResult(0, 0, 0));
        await ShouldHavePaidBothOnceAsync();
    }

    private async Task ShouldHavePaidBothOnceAsync()
    {
        _money.WalletOf(_first)!.Balance.Should().Be(150);
        _money.WalletOf(_second)!.Balance.Should().Be(150);
        (
            await _money.Db.CurrencyLedgerEntries.CountAsync(e =>
                e.EntryType == CurrencyEntryType.EarnGame
            )
        )
            .Should()
            .Be(2);
        (await _money.Db.GamePlays.CountAsync(p => p.GameSessionId == Session)).Should().Be(2);
        _money.Bus.Published.OfType<GamePlayedEvent>().Should().HaveCount(2);
    }

    private async Task<Result<LiveGameSettlementResult>> EndAsync()
    {
        using IServiceScope scope = _money.Services.CreateScope();
        return await scope
            .ServiceProvider.GetRequiredService<IGameService>()
            .SettleLiveGameAsync(
                MoneyHistoryFixture.Channel,
                new(Session, Game, "drop_game", [Win(_first), Win(_second)])
            );
    }

    private static LiveGameSettlementAward Win(Guid viewer) =>
        new(viewer, Guid.Empty, 0, GameOutcome.Win, 50, null, null);

    private async Task OpenWalletAsync(Guid viewer)
    {
        using IServiceScope scope = _money.Services.CreateScope();
        await scope
            .ServiceProvider.GetRequiredService<ICurrencyAccountService>()
            .GetOrCreateAccountAsync(MoneyHistoryFixture.Channel, viewer);
    }

    /// <summary>A clock that runs one action at its next read, to put a second caller in between.</summary>
    private sealed class HookedClock : TimeProvider
    {
        public Action? OnNextRead { get; set; }

        public override DateTimeOffset GetUtcNow()
        {
            Action? action = OnNextRead;
            OnNextRead = null;
            action?.Invoke();
            return new(MoneyHistoryFixture.Now);
        }
    }
}
