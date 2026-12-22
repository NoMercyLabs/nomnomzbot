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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.EventStore;
using NomNomzBot.Infrastructure.Tests.EventStore;
using NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix;

namespace NomNomzBot.Infrastructure.Tests.Economy;

/// <summary>
/// WP-COR-06b: two requests that open the same wallet at the same time end with one wallet, and both callers
/// get it. Each task has its own connection to one file database, so the unique index really decides the race.
/// </summary>
[Collection("SqliteFileConcurrency")]
public sealed class CurrencyAccountConcurrentCreateTests : IDisposable
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000000d1");
    private static readonly Guid Viewer = Guid.Parse("0192a000-0000-7000-8000-0000000000d2");
    private static readonly FakeTimeProvider Clock = new(new(2026, 6, 21, 12, 0, 0, TimeSpan.Zero));

    private readonly string _dbPath = Path.Combine(
        Path.GetTempPath(),
        $"nomnomz_wallet_race_{Guid.NewGuid():N}.db"
    );

    private string ConnectionString => $"Data Source={_dbPath};Default Timeout=90;Pooling=False";

    public void Dispose()
    {
        using (SqliteConnection ownPool = new(ConnectionString))
            SqliteConnection.ClearPool(ownPool);

        foreach (
            string path in new[]
            {
                _dbPath,
                $"{_dbPath}-wal",
                $"{_dbPath}-shm",
                $"{_dbPath}-journal",
            }
        )
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    private EventStoreTestDbContext NewContext()
    {
        DbContextOptions<EventStoreTestDbContext> options =
            new DbContextOptionsBuilder<EventStoreTestDbContext>()
                .UseSqlite(ConnectionString)
                .Options;
        return new(options);
    }

    [Fact]
    public async Task Concurrent_first_requests_for_one_wallet_end_with_one_wallet_and_every_caller_gets_it()
    {
        using (EventStoreTestDbContext schema = NewContext())
        {
            await schema.Database.EnsureCreatedAsync();
            await schema.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
            // The shared test model does not map the wallet index; add the same one the migrations create.
            await schema.Database.ExecuteSqlRawAsync(
                "CREATE UNIQUE INDEX IX_CurrencyAccounts_BroadcasterId_ViewerUserId "
                    + "ON CurrencyAccounts (BroadcasterId, ViewerUserId) WHERE DeletedAt IS NULL;"
            );
            schema.CurrencyConfigs.Add(
                new()
                {
                    BroadcasterId = Channel,
                    CurrencyName = "points",
                    IsEnabled = true,
                    StartingBalance = 25,
                }
            );
            await schema.SaveChangesAsync();
        }

        Task<Result<CurrencyAccountDto>>[] tasks =
        [
            .. Enumerable
                .Range(0, 8)
                .Select(_ =>
                    Task.Run(async () =>
                    {
                        await using EventStoreTestDbContext db = NewContext();
                        CurrencyAccountService sut = new(
                            db,
                            new TenantSequenceAllocator(db),
                            new EventStoreTestUnitOfWork(db),
                            new CapturingEventBus(),
                            Clock
                        );
                        return await sut.GetOrCreateAccountAsync(Channel, Viewer);
                    })
                ),
        ];

        Result<CurrencyAccountDto>[] results = await Task.WhenAll(tasks);

        results.Should().OnlyContain(r => r.IsSuccess, "no caller may get an error");
        results
            .Select(r => r.Value.Id)
            .Distinct()
            .Should()
            .HaveCount(1, "every caller gets the same wallet");

        using EventStoreTestDbContext verify = NewContext();
        (await verify.CurrencyAccounts.CountAsync(a => a.BroadcasterId == Channel)).Should().Be(1);
        (await verify.CurrencyLedgerEntries.CountAsync(e => e.BroadcasterId == Channel))
            .Should()
            .Be(1, "only the winner writes the opening entry");
    }
}
