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
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Tests.Platform.Templating.Helpers;

/// <summary>
/// The real <see cref="AppDbContext"/> on SQLite, holding the people and opt-outs a template render reads. It is
/// built on first use; <see cref="Reads"/> counts how often a render asked for it.
/// </summary>
internal sealed class OptOutDatabase : IDisposable
{
    private readonly Lazy<SqliteConnection> _connection = new(Open);

    public int Reads { get; private set; }

    public void AddTo(IServiceCollection services) =>
        services.AddScoped<IApplicationDbContext>(_ =>
        {
            Reads++;
            return NewContext();
        });

    public AppDbContext NewContext() => new(Options(_connection.Value));

    public void Save(Action<AppDbContext> seed)
    {
        using AppDbContext db = NewContext();
        seed(db);
        db.SaveChanges();
    }

    /// <summary>A Twitch viewer who opted out, for one channel or for every channel.</summary>
    public void OptOut(
        Guid broadcasterId,
        string twitchUserId,
        bool everyChannel,
        Guid? userId = null
    ) =>
        Save(db =>
        {
            User person = new()
            {
                Id = userId ?? Guid.NewGuid(),
                TwitchUserId = twitchUserId,
                Username = "user" + twitchUserId,
                UsernameNormalized = "user" + twitchUserId,
                DisplayName = "User" + twitchUserId,
                PrivacyOptOutEverywhere = everyChannel,
            };
            db.Users.Add(person);
            if (!everyChannel)
                db.LeaderboardOptOuts.Add(
                    new LeaderboardOptOut
                    {
                        BroadcasterId = broadcasterId,
                        ViewerUserId = person.Id,
                        ViewerTwitchUserId = twitchUserId,
                        OptedOutAt = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc),
                    }
                );
        });

    public void Dispose()
    {
        if (_connection.IsValueCreated)
            _connection.Value.Dispose();
    }

    private static DbContextOptions<AppDbContext> Options(SqliteConnection connection) =>
        new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;

    private static SqliteConnection Open()
    {
        SqliteConnection connection = new("DataSource=:memory:");
        connection.Open();
        using AppDbContext db = new(Options(connection));
        db.Database.EnsureCreated();
        // Partial graphs only: rows stand without the channel and owner they normally require.
        db.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");
        return connection;
    }
}
