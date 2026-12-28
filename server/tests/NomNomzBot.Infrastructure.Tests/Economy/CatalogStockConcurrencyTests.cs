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
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.EventStore;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.EventStore;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Economy;

/// <summary>
/// Proves S004b: <c>CatalogService.PurchaseAsync</c> no longer decides stock availability from a stale
/// in-memory <c>item.StockRemaining</c> read. Each concurrent purchase opens its OWN
/// <see cref="SqliteConnection"/> against a shared FILE-backed database (like
/// <c>CurrencyBalanceConcurrencyTests</c>), so the race is genuinely arbitrated by SQLite's own locking
/// rather than by C# awaiting one connection.
/// </summary>
[Collection("SqliteFileConcurrency")]
public sealed class CatalogStockConcurrencyTests : IDisposable
{
    private static readonly Guid Channel = Guid.Parse("0192b000-0000-7000-8000-0000000000e1");
    private static readonly FakeTimeProvider Clock = new(new(2026, 6, 21, 12, 0, 0, TimeSpan.Zero));

    private readonly string _dbPath = Path.Combine(
        Path.GetTempPath(),
        $"nomnomz_catalog_race_{Guid.NewGuid():N}.db"
    );

    private string ConnectionString => $"Data Source={_dbPath};Default Timeout=90;Pooling=False";

    public void Dispose()
    {
        // S119: SqliteConnection.ClearAllPools() flushes EVERY pooled native handle process-wide, including
        // ones other test classes running concurrently (xUnit's default cross-class parallelism) are
        // actively using — a documented source of a native e_sqlite3 crash with no managed exception and no
        // dump. Scope the flush to THIS test's own connection string so it only releases handles this test
        // opened.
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

    private CatalogService NewCatalogService(EventStoreTestDbContext db)
    {
        EventStoreTestUnitOfWork uow = new(db);
        TenantSequenceAllocator allocator = new(db);
        CurrencyAccountService accounts = new(db, allocator, uow, new NoOpEventBus(), Clock);
        return new(
            db,
            accounts,
            new NoOpEventBus(),
            Clock,
            new(Substitute.For<ICommandInvoker>()),
            new OutboundSanctionAccessor(),
            NullLogger<CatalogService>.Instance
        );
    }

    [Fact]
    public async Task Concurrent_purchases_of_a_one_stock_item_leave_exactly_one_winner_and_stock_never_negative()
    {
        using (EventStoreTestDbContext schema = NewContext())
        {
            await schema.Database.EnsureCreatedAsync();
            await schema.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
        }

        const int concurrency = 10;
        Guid itemId;

        using (EventStoreTestDbContext seed = NewContext())
        {
            seed.CurrencyConfigs.Add(
                new()
                {
                    BroadcasterId = Channel,
                    CurrencyName = "points",
                    IsEnabled = true,
                    StartingBalance = 0,
                }
            );
            CatalogItem item = new()
            {
                BroadcasterId = Channel,
                Name = "Last One",
                NameNormalized = "last-one",
                SinkType = "none",
                Cost = 10,
                IsEnabled = true,
                Permission = "Everyone",
                StockLimit = 1,
                StockRemaining = 1,
            };
            seed.CatalogItems.Add(item);
            itemId = item.Id;

            for (int i = 0; i < concurrency; i++)
                seed.CurrencyAccounts.Add(
                    new()
                    {
                        BroadcasterId = Channel,
                        ViewerUserId = Guid.Parse($"0192b000-0000-7000-8000-0000000{i:D5}"),
                        ViewerTwitchUserId = string.Empty,
                        Balance = 100, // plenty for each buyer's own debit
                    }
                );
            await seed.SaveChangesAsync();
        }

        Task<Result<CatalogPurchaseDto>>[] tasks =
        [
            .. Enumerable
                .Range(0, concurrency)
                .Select(i =>
                    Task.Run(async () =>
                    {
                        await using EventStoreTestDbContext db = NewContext();
                        CatalogService sut = NewCatalogService(db);
                        return await sut.PurchaseAsync(
                            Channel,
                            new(
                                itemId,
                                Guid.Parse($"0192b000-0000-7000-8000-0000000{i:D5}"),
                                InputArgs: null,
                                RoleLevel: 100,
                                IdempotencyKey: null
                            )
                        );
                    })
                ),
        ];

        Result<CatalogPurchaseDto>[] results = await Task.WhenAll(tasks);

        results.Count(r => r.IsSuccess).Should().Be(1, "only one unit of stock was available");
        results
            .Where(r => r.IsFailure)
            .Select(r => r.ErrorCode)
            .Should()
            .OnlyContain(code => code == "OUT_OF_STOCK");

        using EventStoreTestDbContext verify = NewContext();
        int? finalStock = await verify
            .CatalogItems.Where(i => i.Id == itemId)
            .Select(i => i.StockRemaining)
            .FirstAsync();
        finalStock.Should().Be(0);
        finalStock.Should().BeGreaterThanOrEqualTo(0);

        int completedPurchases = await verify.CatalogPurchases.CountAsync(p =>
            p.CatalogItemId == itemId && p.Status == CatalogPurchaseStatus.Completed
        );
        completedPurchases.Should().Be(1, "no oversell: exactly one purchase actually completed");
    }

    [Fact]
    public async Task One_payment_asked_many_times_at_the_same_moment_buys_and_pays_once()
    {
        const int concurrency = 8;
        Guid buyer = Guid.Parse("0192b000-0000-7000-8000-0000000000e3");
        Guid payment = Guid.Parse("0192b000-0000-7000-8000-0000000000e4");
        CatalogItem item = new()
        {
            BroadcasterId = Channel,
            Name = "Air horn",
            NameNormalized = "air horn",
            SinkType = "none",
            Cost = 10,
            IsEnabled = true,
            Permission = "Everyone",
            StockLimit = 50,
            StockRemaining = 50,
        };
        await using (EventStoreTestDbContext seed = NewContext())
        {
            await seed.Database.EnsureCreatedAsync();
            await seed.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
            seed.CurrencyConfigs.Add(
                new()
                {
                    BroadcasterId = Channel,
                    CurrencyName = "points",
                    IsEnabled = true,
                    StartingBalance = 0,
                }
            );
            seed.CurrencyAccounts.Add(
                new()
                {
                    BroadcasterId = Channel,
                    ViewerUserId = buyer,
                    ViewerTwitchUserId = string.Empty,
                    Balance = 100,
                }
            );
            seed.CatalogItems.Add(item);
            await seed.SaveChangesAsync();
        }

        Result<CatalogPurchaseDto>[] results = await Task.WhenAll(
            Enumerable
                .Range(0, concurrency)
                .Select(_ =>
                    Task.Run(async () =>
                    {
                        await using EventStoreTestDbContext db = NewContext();
                        return await NewCatalogService(db)
                            .PurchaseOnceAsync(
                                Channel,
                                new(item.Id, buyer, null, 0, IdempotencyKey: null),
                                payment
                            );
                    })
                )
        );

        results.Count(r => r.IsSuccess).Should().Be(1);
        results
            .Where(r => r.IsFailure)
            .Should()
            .OnlyContain(r => r.ErrorCode == "ALREADY_RECORDED");
        await using EventStoreTestDbContext verify = NewContext();
        long balance = await verify
            .CurrencyAccounts.Where(a => a.BroadcasterId == Channel && a.ViewerUserId == buyer)
            .Select(a => a.Balance)
            .SingleAsync();
        balance.Should().Be(90, "the 10 points are taken once");
        (await verify.CatalogPurchases.CountAsync()).Should().Be(1);
        (await verify.CatalogItems.SingleAsync()).StockRemaining.Should().Be(49);
    }

    [Fact]
    public async Task Refunds_of_one_purchase_at_the_same_moment_pay_and_restock_once()
    {
        const int concurrency = 8;
        Guid buyer = Guid.Parse("0192b000-0000-7000-8000-0000000000e2");
        CatalogItem item = new()
        {
            BroadcasterId = Channel,
            Name = "Refund Me",
            NameNormalized = "refund me",
            SinkType = "none",
            Cost = 30,
            IsEnabled = true,
            Permission = "Everyone",
            StockLimit = 5,
            StockRemaining = 5,
        };
        long purchaseId;
        await using (EventStoreTestDbContext seed = NewContext())
        {
            await seed.Database.EnsureCreatedAsync();
            await seed.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
            seed.CurrencyConfigs.Add(
                new()
                {
                    BroadcasterId = Channel,
                    CurrencyName = "points",
                    IsEnabled = true,
                    StartingBalance = 100,
                }
            );
            seed.CatalogItems.Add(item);
            await seed.SaveChangesAsync();
            Result<CatalogPurchaseDto> bought = await NewCatalogService(seed)
                .PurchaseAsync(Channel, new(item.Id, buyer, null, 0, null));
            purchaseId = bought.Value.Id;
        }

        Result<CatalogPurchaseDto>[] results = await Task.WhenAll(
            Enumerable
                .Range(0, concurrency)
                .Select(_ =>
                    Task.Run(async () =>
                    {
                        await using EventStoreTestDbContext db = NewContext();
                        return await NewCatalogService(db)
                            .RefundPurchaseAsync(Channel, purchaseId, new("twice", buyer));
                    })
                )
        );

        await using EventStoreTestDbContext verify = NewContext();
        long balance = await verify
            .CurrencyAccounts.Where(a => a.BroadcasterId == Channel && a.ViewerUserId == buyer)
            .Select(a => a.Balance)
            .SingleAsync();
        balance.Should().Be(100, "the 30 points come back once");
        (await verify.CatalogItems.SingleAsync()).StockRemaining.Should().Be(5);
        int credits = await verify.CurrencyLedgerEntries.CountAsync(e =>
            e.EntryType == CurrencyEntryType.RefundCatalog
        );
        credits.Should().Be(1);
        results.Count(r => r.IsSuccess).Should().Be(1);
        results
            .Where(r => r.IsFailure)
            .Should()
            .OnlyContain(r => r.ErrorCode == "ALREADY_REFUNDED");
    }

    private sealed class NoOpEventBus : IEventBus
    {
        public Task PublishAsync<TEvent>(
            TEvent @event,
            CancellationToken cancellationToken = default
        )
            where TEvent : class, IDomainEvent => Task.CompletedTask;

        public void PublishFireAndForget<TEvent>(TEvent @event)
            where TEvent : class, IDomainEvent { }
    }
}
