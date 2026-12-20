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

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// The production <see cref="AppDbContext"/> over its own private in-memory SQLite database, for tests that
/// read across channels, memberships, accounts and their Twitch connections. The context owns the connection
/// and closes it on dispose. Foreign keys are off so a test seeds only the rows it reads.
/// </summary>
internal static class SqliteAppDbContext
{
    public static AppDbContext Open()
    {
        AppDbContext db = new(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite("DataSource=:memory:").Options
        );
        db.Database.OpenConnection();
        db.Database.EnsureCreated();
        db.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");
        return db;
    }
}
