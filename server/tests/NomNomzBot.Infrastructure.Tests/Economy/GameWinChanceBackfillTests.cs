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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Infrastructure.BackgroundServices;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.Tests.EventStore;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Economy;

/// <summary>
/// Proves the one-time fill of saved games that have no win chance: the count is reported first (read-only),
/// then every row whose game type has a catalog chance gets that chance, games without one stay empty and are
/// named, a chance a streamer already set is never touched, and a second pass finds nothing left to fill.
/// </summary>
public sealed class GameWinChanceBackfillTests
{
    private static readonly Guid ChannelA = Guid.Parse("0192a000-0000-7000-8000-0000000000c1");
    private static readonly Guid ChannelB = Guid.Parse("0192a000-0000-7000-8000-0000000000c2");

    [Fact]
    public async Task Count_reports_empty_chances_and_changes_nothing()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        EventStoreTestDbContext db = database.NewContext();
        Seed(db);
        GameWinChanceBackfillService sut = NewService(db);

        GameWinChanceBackfillResult count = await sut.CountAsync(CancellationToken.None);

        count.Fillable.Should().Be(3);
        count.LeftEmpty.Should().BeEquivalentTo(new[] { "duel" });
        db.GameConfigs.Count(g => g.WinChancePercent == null).Should().Be(4);
    }

    [Fact]
    public async Task Fill_gives_every_catalog_game_its_default_and_keeps_set_values()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        EventStoreTestDbContext db = database.NewContext();
        Seed(db);
        GameWinChanceBackfillService sut = NewService(db);

        GameWinChanceBackfillResult result = await sut.RunOnceAsync(CancellationToken.None);

        result.Fillable.Should().Be(3);
        List<GameConfig> rows = await db
            .GameConfigs.AsNoTracking()
            .IgnoreQueryFilters()
            .ToListAsync();
        rows.Single(g => g.BroadcasterId == ChannelA && g.GameType == "coinflip")
            .WinChancePercent.Should()
            .Be(50m);
        rows.Single(g => g.BroadcasterId == ChannelA && g.GameType == "slots")
            .WinChancePercent.Should()
            .Be(30m);
        rows.Single(g => g.BroadcasterId == ChannelB && g.GameType == "dice")
            .WinChancePercent.Should()
            .Be(50m);
        rows.Single(g => g.BroadcasterId == ChannelB && g.GameType == "coinflip")
            .WinChancePercent.Should()
            .Be(77m);
        rows.Single(g => g.GameType == "duel").WinChancePercent.Should().BeNull();
        rows.Where(g => g.IsEnabled && g.GameType != "duel")
            .Should()
            .OnlyContain(g => g.WinChancePercent != null);

        (await sut.CountAsync(CancellationToken.None)).Fillable.Should().Be(0);
    }

    private static void Seed(EventStoreTestDbContext db)
    {
        db.GameConfigs.AddRange(
            Game(ChannelA, "coinflip", true, null),
            Game(ChannelA, "slots", true, null),
            Game(ChannelA, "duel", true, null),
            Game(ChannelB, "dice", false, null),
            Game(ChannelB, "coinflip", true, 77m)
        );
        db.SaveChanges();
    }

    private static GameConfig Game(Guid channel, string type, bool enabled, decimal? chance) =>
        new()
        {
            BroadcasterId = channel,
            GameType = type,
            Category = GameCategory.Gambling,
            IsEnabled = enabled,
            WinChancePercent = chance,
            Permission = "Everyone",
        };

    private static GameWinChanceBackfillService NewService(IApplicationDbContext db) =>
        new(
            new SingleContextScopeFactory(db),
            new SharedFakeRunOnceGuard(),
            NullLogger<GameWinChanceBackfillService>.Instance
        );

    private sealed class SingleContextScopeFactory(IApplicationDbContext db) : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => new Scope(db);

        private sealed class Scope(IApplicationDbContext db) : IServiceScope, IServiceProvider
        {
            public IServiceProvider ServiceProvider => this;

            public object? GetService(Type serviceType) =>
                serviceType == typeof(IApplicationDbContext) ? db : null;

            public void Dispose() { }
        }
    }
}
