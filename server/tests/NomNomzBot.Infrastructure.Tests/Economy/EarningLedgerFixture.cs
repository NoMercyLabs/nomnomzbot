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

using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.EventStore;
using NomNomzBot.Infrastructure.Tests.EventStore;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Economy;

/// <summary>
/// A channel with points switched on, the real earning service over the real SQLite ledger, and a user
/// service that maps platform ids to user ids. The earning-handler tests share it.
/// </summary>
internal sealed class EarningLedgerFixture : IDisposable
{
    public static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000000e1");
    private static readonly FakeTimeProvider Clock = new(new(2026, 6, 21, 12, 0, 0, TimeSpan.Zero));

    private readonly SqliteTestDatabase _database = SqliteTestDatabase.Open();

    public EarningLedgerFixture()
    {
        Db = _database.NewContext();
        RecordingEventBus bus = new();
        CurrencyAccountService accounts = new(
            Db,
            new TenantSequenceAllocator(Db),
            new EventStoreTestUnitOfWork(Db),
            bus,
            Clock
        );
        Earning = new(Db, accounts, bus, Clock);
        Users = Substitute.For<IUserService>();
        Db.CurrencyConfigs.Add(
            new()
            {
                BroadcasterId = Channel,
                CurrencyName = "points",
                IsEnabled = true,
                StartingBalance = 0,
            }
        );
        Db.SaveChanges();
    }

    public EventStoreTestDbContext Db { get; }

    public CurrencyEarningService Earning { get; }

    public IUserService Users { get; }

    public void AddRule(EarningSource source, long rate, int? minRoleLevel = null)
    {
        Db.EarningRules.Add(
            new()
            {
                BroadcasterId = Channel,
                Source = source,
                IsEnabled = true,
                Rate = rate,
                MinRoleLevel = minRoleLevel,
            }
        );
        Db.SaveChanges();
    }

    /// <summary>The user service resolves <paramref name="platformUserId"/> to <paramref name="userId"/>.</summary>
    public void KnowViewer(string platformUserId, Guid userId)
    {
        Users
            .GetOrCreateAsync(
                platformUserId,
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new UserDto(
                        userId.ToString(),
                        platformUserId,
                        platformUserId,
                        null,
                        null,
                        DateTime.UnixEpoch,
                        DateTime.UnixEpoch
                    )
                )
            );
    }

    /// <summary>The earnings paid to <paramref name="userId"/>; the zero line that opens a wallet is left out.</summary>
    public List<CurrencyLedgerEntry> EarningsOf(Guid userId) =>
        Db
            .CurrencyLedgerEntries.Where(entry =>
                entry.ViewerUserId == userId
                && entry.SourceType == CurrencyLedgerSourceType.EarningRule
            )
            .ToList();

    public void Dispose() => _database.Dispose();
}
