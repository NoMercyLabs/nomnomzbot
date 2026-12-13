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

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Tests.Stream.AdBreak;

/// <summary>The one in-memory database setup the ad scheduler tests share: the schema plus the channel the policy row points at.</summary>
internal static class AdSchedulerTestDb
{
    public static AppDbContext NewDb(SqliteConnection connection) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);

    public static void Prepare(SqliteConnection connection, Guid channelId)
    {
        using AppDbContext db = NewDb(connection);
        db.Database.EnsureCreated();
        db.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");
        db.Channels.Add(
            new Channel
            {
                Id = channelId,
                OwnerUserId = Guid.CreateVersion7(),
                Provider = AuthEnums.Platform.Twitch,
                ExternalChannelId = "ext-ads",
                Name = "ads",
                NameNormalized = "ads",
                IsOnboarded = true,
            }
        );
        db.SaveChanges();
    }
}
