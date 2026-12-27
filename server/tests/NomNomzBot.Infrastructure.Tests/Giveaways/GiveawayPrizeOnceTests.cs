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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Giveaways.Dtos;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Giveaways.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.Giveaways;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.EventStore;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Giveaways;

/// <summary>
/// Proves a prize goes out once and is never lost, against real database transactions: two draws of
/// one giveaway, a currency prize through the real ledger, and a prize that could not be set aside.
/// </summary>
public sealed class GiveawayPrizeOnceTests
{
    private static readonly Guid Tenant = Guid.Parse("0193d000-0000-7000-8000-0000000000a1");
    private static readonly FakeTimeProvider Clock = new(new(2026, 6, 21, 12, 0, 0, TimeSpan.Zero));

    /// <summary>The production transaction seam over the test context.</summary>
    private sealed class TransactionalUnitOfWork(DbContext db) : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken ct = default) =>
            db.SaveChangesAsync(ct);

        public Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken ct = default
        ) => db.ExecuteInTransactionAsync(operation, ct);

        public Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken ct = default,
            Func<T, bool>? shouldCommit = null
        ) => db.ExecuteInTransactionAsync(operation, ct, shouldCommit);

        public Task BeginTransactionAsync(CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task CommitTransactionAsync(CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task RollbackTransactionAsync(CancellationToken ct = default) =>
            throw new NotSupportedException();
    }

    private static CurrencyAccountService Accounts(AuthDbContext db) =>
        new(
            db,
            new CountingTenantSequenceAllocator(),
            new TransactionalUnitOfWork(db),
            new RecordingEventBus(),
            Clock
        );

    private static GiveawayFulfillment Fulfillment(AuthDbContext db) =>
        new(
            db,
            Accounts(db),
            new ServiceCollection()
                .AddScoped<IPipelineEngine>(_ => Substitute.For<IPipelineEngine>())
                .BuildServiceProvider(),
            [],
            Substitute.For<IInboundOriginChatSender>(),
            Substitute.For<ITokenProtector>(),
            Clock,
            new OutboundSanctionAccessor(),
            NullLogger<GiveawayFulfillment>.Instance
        );

    private static GiveawayService Service(AuthDbContext db, IGiveawayFulfillment fulfillment) =>
        new(
            db,
            new TransactionalUnitOfWork(db),
            Substitute.For<IEventBus>(),
            Accounts(db),
            fulfillment,
            Substitute.For<IAgeConsentService>(),
            Clock,
            NullLogger<GiveawayService>.Instance
        );

    // A closed giveaway of 100 points with one entrant, as the streamer sees it before the draw.
    private static Guid SeedClosedDraw(string databaseName)
    {
        using AuthDbContext db = AuthTestBuilder.NewContext(databaseName);
        db.CurrencyConfigs.Add(
            new()
            {
                BroadcasterId = Tenant,
                CurrencyName = "points",
                IsEnabled = true,
                StartingBalance = 0,
            }
        );
        Giveaway giveaway = new()
        {
            BroadcasterId = Tenant,
            Title = "Points",
            EntryMode = GiveawayEntryMode.Keyword,
            Keyword = "!win",
            PrizeMode = GiveawayPrizeMode.Currency,
            PrizeCurrencyAmount = 100,
            WinnerCount = 1,
            Status = GiveawayStatus.Closed,
        };
        db.Giveaways.Add(giveaway);
        db.GiveawayEntries.Add(
            new()
            {
                BroadcasterId = Tenant,
                GiveawayId = giveaway.Id,
                ViewerUserId = Guid.CreateVersion7(),
                ViewerTwitchUserId = "111",
                EnteredAt = Clock.GetUtcNow().UtcDateTime,
            }
        );
        db.SaveChanges();
        return giveaway.Id;
    }

    [Fact]
    public async Task A_currency_prize_is_paid_inside_the_draw()
    {
        string database = Guid.NewGuid().ToString();
        Guid giveawayId = SeedClosedDraw(database);
        using AuthDbContext db = AuthTestBuilder.NewContext(database);

        Result<IReadOnlyList<GiveawayWinnerDto>> drawn = await Service(db, Fulfillment(db))
            .DrawAsync(Tenant, giveawayId);

        drawn.IsSuccess.Should().BeTrue(drawn.ErrorMessage);
        using AuthDbContext after = AuthTestBuilder.NewContext(database);
        // A new wallet also writes its opening entry of 0 points; that is not a prize.
        after
            .CurrencyLedgerEntries.Single(e => e.SourceType != CurrencyLedgerSourceType.AccountOpen)
            .Amount.Should()
            .Be(100);
        after.CurrencyAccounts.Single().Balance.Should().Be(100);
        after.Giveaways.Single().Status.Should().Be(GiveawayStatus.Drawn);
    }

    // Two people click Draw: the second one read the giveaway before the first one finished.
    [Fact]
    public async Task A_second_draw_of_the_same_giveaway_pays_nothing()
    {
        string database = Guid.NewGuid().ToString();
        Guid giveawayId = SeedClosedDraw(database);
        using AuthDbContext first = AuthTestBuilder.NewContext(database);
        using AuthDbContext second = AuthTestBuilder.NewContext(database);
        second.Giveaways.Single().Status.Should().Be(GiveawayStatus.Closed);

        await Service(first, Fulfillment(first)).DrawAsync(Tenant, giveawayId);
        Result<IReadOnlyList<GiveawayWinnerDto>> late = await Service(second, Fulfillment(second))
            .DrawAsync(Tenant, giveawayId);

        late.IsFailure.Should().BeTrue();
        using AuthDbContext after = AuthTestBuilder.NewContext(database);
        after.GiveawayWinners.Count().Should().Be(1);
        after
            .CurrencyLedgerEntries.Count(e => e.SourceType != CurrencyLedgerSourceType.AccountOpen)
            .Should()
            .Be(1);
        after.CurrencyAccounts.Single().Balance.Should().Be(100);
    }

    [Fact]
    public async Task A_prize_that_cannot_be_set_aside_leaves_the_giveaway_to_draw_again()
    {
        string database = Guid.NewGuid().ToString();
        Guid giveawayId = SeedClosedDraw(database);
        using AuthDbContext db = AuthTestBuilder.NewContext(database);
        IGiveawayFulfillment failing = Substitute.For<IGiveawayFulfillment>();
        failing
            .ReserveAsync(
                Arg.Any<Giveaway>(),
                Arg.Any<GiveawayWinner>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure("The ledger is closed.", "STUB"));

        Result<IReadOnlyList<GiveawayWinnerDto>> drawn = await Service(db, failing)
            .DrawAsync(Tenant, giveawayId);

        drawn.IsFailure.Should().BeTrue();
        await failing
            .DidNotReceiveWithAnyArgs()
            .DeliverAsync(default!, default!, Arg.Any<CancellationToken>());
        using AuthDbContext after = AuthTestBuilder.NewContext(database);
        after.Giveaways.Single().Status.Should().Be(GiveawayStatus.Closed);
        after.GiveawayWinners.Count().Should().Be(0);
    }
}
