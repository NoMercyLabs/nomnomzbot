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
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.EventStore;
using NomNomzBot.Infrastructure.Tests.EventStore;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Economy;

/// <summary>
/// WP-COR-06c: two first payments at once end with one wallet and both amounts. SQLite lets only one writer
/// in, so the Postgres interleaving is staged: a rival payment opens the wallet after this payment looked for
/// it and before this payment inserts it. The unique index then refuses the second insert for real.
/// </summary>
public sealed class CurrencyAccountOpenRaceTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000000f1");
    private static readonly Guid OtherChannel = Guid.Parse("0192a000-0000-7000-8000-0000000000f2");
    private static readonly Guid Viewer = Guid.Parse("0192a000-0000-7000-8000-0000000000f3");
    private static readonly Guid Sender = Guid.Parse("0192a000-0000-7000-8000-0000000000f4");
    private static readonly FakeTimeProvider Clock = new(new(2026, 6, 21, 12, 0, 0, TimeSpan.Zero));

    private const long Starting = 25;
    private const long RivalAmount = 10;
    private const long OwnAmount = 15;

    [Fact]
    public async Task A_payment_that_loses_the_wallet_race_lands_on_the_winners_wallet()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        await SeedAsync(database);
        await using EventStoreTestDbContext db = database.NewContext([new RivalPayment()]);
        // A change the caller still has pending must survive the refused wallet insert.
        db.CurrencyConfigs.Add(Config(OtherChannel));

        Result<CurrencyLedgerEntryDto> own = await Service(db, new EventStoreTestUnitOfWork(db))
            .PostLedgerEntryAsync(Channel, Payment(OwnAmount));

        own.IsSuccess.Should().BeTrue();
        own.Value.BalanceAfter.Should().Be(Starting + RivalAmount + OwnAmount);
        await AssertOneWalletHoldsBothPaymentsAsync(database, OwnAmount);
        await using EventStoreTestDbContext verify = database.NewContext();
        (await verify.CurrencyConfigs.CountAsync(config => config.BroadcasterId == OtherChannel))
            .Should()
            .Be(1);
    }

    [Fact]
    public async Task A_transfer_that_loses_the_recipient_wallet_race_pays_into_the_winners_wallet()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        await SeedAsync(database);
        await using (EventStoreTestDbContext setup = database.NewContext())
            await Service(setup, new EventStoreTestUnitOfWork(setup))
                .GetOrCreateAccountAsync(Channel, Sender);
        await using EventStoreTestDbContext db = database.NewContext([new RivalPayment()]);

        Result<TransferResultDto> transfer = await Service(db, new EventStoreTestUnitOfWork(db))
            .TransferAsync(Channel, new(Sender, Viewer, OwnAmount, "gift", null));

        transfer.IsSuccess.Should().BeTrue();
        transfer.Value.Credit.BalanceAfter.Should().Be(Starting + RivalAmount + OwnAmount);
        transfer.Value.Debit.BalanceAfter.Should().Be(Starting - OwnAmount);
        await AssertOneWalletHoldsBothPaymentsAsync(database, OwnAmount);
    }

    private static async Task AssertOneWalletHoldsBothPaymentsAsync(
        SqliteTestDatabase database,
        long ownAmount
    )
    {
        await using EventStoreTestDbContext verify = database.NewContext();
        CurrencyAccount wallet = await verify.CurrencyAccounts.SingleAsync(account =>
            account.BroadcasterId == Channel && account.ViewerUserId == Viewer
        );
        wallet.Balance.Should().Be(Starting + RivalAmount + ownAmount);

        List<CurrencyLedgerEntry> entries = await verify
            .CurrencyLedgerEntries.Where(entry => entry.ViewerUserId == Viewer)
            .OrderBy(entry => entry.TenantPosition)
            .ToListAsync();
        entries.Select(entry => entry.Amount).Should().Equal(Starting, RivalAmount, ownAmount);
        entries.Should().OnlyContain(entry => entry.AccountId == wallet.Id);
    }

    private static async Task SeedAsync(SqliteTestDatabase database)
    {
        await using EventStoreTestDbContext db = database.NewContext();
        await db.CreateWalletIndexAsync();
        db.CurrencyConfigs.Add(Config(Channel));
        await db.SaveChangesAsync();
    }

    private static CurrencyConfig Config(Guid channel) =>
        new()
        {
            BroadcasterId = channel,
            CurrencyName = "points",
            IsEnabled = true,
            StartingBalance = Starting,
        };

    private static CurrencyAccountService Service(
        EventStoreTestDbContext db,
        IUnitOfWork unitOfWork
    ) => new(db, new TenantSequenceAllocator(db), unitOfWork, new RecordingEventBus(), Clock);

    private static PostLedgerEntryCommand Payment(long amount) =>
        new(
            Viewer,
            amount,
            nameof(CurrencyEntryType.AdminAdjust),
            SourceType: null,
            SourceId: null,
            EventId: null,
            Reason: null,
            ActorUserId: null,
            IdempotencyKey: null
        );

    /// <summary>Pays the viewer through the real service just before the first insert of their wallet.</summary>
    private sealed class RivalPayment : SaveChangesInterceptor
    {
        private bool _paid;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            DbContext loser = eventData.Context!;
            bool opening = loser
                .ChangeTracker.Entries<CurrencyAccount>()
                .Any(entry =>
                    entry.State == EntityState.Added && entry.Entity.ViewerUserId == Viewer
                );
            if (_paid || !opening)
                return result;
            _paid = true;

            DbContextOptions<EventStoreTestDbContext> options =
                new DbContextOptionsBuilder<EventStoreTestDbContext>()
                    .UseSqlite(loser.Database.GetDbConnection())
                    .Options;
            await using EventStoreTestDbContext rival = new(options);
            await rival.Database.UseTransactionAsync(
                loser.Database.CurrentTransaction!.GetDbTransaction(),
                cancellationToken
            );
            Result<CurrencyLedgerEntryDto> paid = await Service(rival, new JoinedUnitOfWork(rival))
                .PostLedgerEntryAsync(Channel, Payment(RivalAmount), cancellationToken);
            paid.IsSuccess.Should().BeTrue("the rival payment is the one that wins the race");
            return result;
        }
    }

    /// <summary>Runs the rival's work in the transaction that is already open on its connection.</summary>
    private sealed class JoinedUnitOfWork(EventStoreTestDbContext db) : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
            db.SaveChangesAsync(cancellationToken);

        public Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken = default
        ) => operation(cancellationToken);

        public Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken = default,
            Func<T, bool>? shouldCommit = null
        ) => operation(cancellationToken);

        public Task BeginTransactionAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task CommitTransactionAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task RollbackTransactionAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
