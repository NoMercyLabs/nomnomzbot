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
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Infrastructure.Platform.Persistence.Configurations;

namespace NomNomzBot.Infrastructure.Tests.Economy;

/// <summary>
/// WP-COR-06: one wallet per viewer per channel is enforced by the database, not only by the service's lazy
/// create. A real relational provider enforces the unique index; the in-memory provider would ignore it.
/// </summary>
public sealed class CurrencyAccountUniqueWalletTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000000c1");
    private static readonly Guid OtherChannel = Guid.Parse("0192a000-0000-7000-8000-0000000000c2");
    private static readonly Guid Viewer = Guid.Parse("0192a000-0000-7000-8000-0000000000c3");

    private sealed class WalletDbContext(DbContextOptions<WalletDbContext> options)
        : DbContext(options)
    {
        public DbSet<CurrencyAccount> CurrencyAccounts => Set<CurrencyAccount>();

        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.ApplyConfiguration(new CurrencyAccountConfiguration());
    }

    private static WalletDbContext Open(SqliteConnection connection)
    {
        DbContextOptions<WalletDbContext> options = new DbContextOptionsBuilder<WalletDbContext>()
            .UseSqlite(connection)
            .Options;
        WalletDbContext db = new(options);
        db.Database.EnsureCreated();
        return db;
    }

    private static CurrencyAccount Wallet(Guid channel, Guid viewer) =>
        new()
        {
            BroadcasterId = channel,
            ViewerUserId = viewer,
            ViewerTwitchUserId = "hash",
        };

    [Fact]
    public async Task A_second_active_wallet_for_the_same_channel_and_viewer_is_rejected_by_the_database()
    {
        using SqliteConnection connection = new("DataSource=:memory:");
        connection.Open();
        await using WalletDbContext db = Open(connection);
        db.CurrencyAccounts.Add(Wallet(Channel, Viewer));
        await db.SaveChangesAsync();

        db.CurrencyAccounts.Add(Wallet(Channel, Viewer));
        Func<Task> second = () => db.SaveChangesAsync();

        await second.Should().ThrowAsync<DbUpdateException>();
        db.ChangeTracker.Clear();
        (await db.CurrencyAccounts.CountAsync())
            .Should()
            .Be(1, "the duplicate insert must not persist");
    }

    [Fact]
    public async Task Another_channel_and_a_soft_deleted_wallet_do_not_collide()
    {
        using SqliteConnection connection = new("DataSource=:memory:");
        connection.Open();
        await using WalletDbContext db = Open(connection);
        CurrencyAccount retired = Wallet(Channel, Viewer);
        retired.DeletedAt = DateTime.UtcNow;
        db.CurrencyAccounts.Add(retired);
        db.CurrencyAccounts.Add(Wallet(OtherChannel, Viewer));
        db.CurrencyAccounts.Add(Wallet(Channel, Viewer));

        await db.SaveChangesAsync();

        (await db.CurrencyAccounts.CountAsync()).Should().Be(3);
    }
}
