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
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// The real model with two people, and on request a row of each of them in every table that has a person as its key.
/// </summary>
internal sealed class PersonTableFixture : IDisposable
{
    private readonly OneTestDatabase _database;

    public PersonTableFixture(bool checksForeignKeys)
    {
        _database = new(checksForeignKeys);
        using AppDbContext db = NewDbContext();
        db.Database.EnsureCreated();
    }

    public void Dispose() => _database.Dispose();

    public AppDbContext NewDbContext() =>
        new(_database.OptionsFor<AppDbContext>(), Substitute.For<ICurrentTenantService>());

    public static List<IEntityType> KeyedTables(AppDbContext db, Func<PersonTable, bool> wanted) =>
        [
            .. PersonDataTables
                .All.Where(entry => entry.Keys.Count > 0 && wanted(entry))
                .Select(entry =>
                    db.Model.GetEntityTypes().First(type => type.GetTableName() == entry.Table)
                ),
        ];

    public async Task SeedAsync(IReadOnlyList<IEntityType> tables)
    {
        await using AppDbContext db = NewDbContext();
        db.Users.Add(PersonTableRows.NewUser(PersonTableRows.SubjectUser));
        db.Users.Add(PersonTableRows.NewUser(PersonTableRows.OtherUser));
        await db.SaveChangesAsync();
        foreach (IEntityType table in tables)
        foreach (Guid person in new[] { PersonTableRows.SubjectUser, PersonTableRows.OtherUser })
        {
            object row = PersonTableRows.NewRow(table, person);
            await PersonTableRows.AddParentsAsync(db, row);
            db.Add(row);
            if (row is ChatMessage line)
                db.Add(PersonTableRows.RemovalOf(line));
            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException exception)
            {
                throw new InvalidOperationException(
                    $"Seeding {table.GetTableName()} failed: {exception.InnerException?.Message}",
                    exception
                );
            }
        }
    }

    public long CountOf(IEntityType table, Guid person)
    {
        PersonTable entry = PersonDataTables.Of(table);
        bool isAccountId = table.GetProperty(entry.Keys[0]).ClrType == typeof(string);
        string value = isAccountId switch
        {
            true => PersonTableRows.AccountIdOf(entry, person),
            false => person.ToString(),
        };
        return CountRows(entry.Table, entry.Keys[0], value);
    }

    /// <summary>How many rows hold one of these values somewhere in the column.</summary>
    public long CountRows(string table, string column, params string[] values)
    {
        using AppDbContext db = NewDbContext();
        string sql =
            $"SELECT COUNT(*) AS \"Value\" FROM \"{table}\" WHERE "
            + string.Join(
                " OR ",
                values.Select((_, index) => $"CAST(\"{column}\" AS TEXT) LIKE {{{index}}}")
            );
        object[] patterns = [.. values.Select(value => $"%{value}%")];
        return db.Database.SqlQueryRaw<long>(sql, patterns).Single();
    }

    /// <summary>The real service; only the token vault, the key store and the sessions are stand-ins.</summary>
    public static ErasureService Service(AppDbContext db)
    {
        IIntegrationTokenVault vault = Substitute.For<IIntegrationTokenVault>();
        vault
            .RevokeConnectionAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        IConsentService consents = Substitute.For<IConsentService>();
        consents
            .WithdrawAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid?>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        ISubjectKeyService keys = Substitute.For<ISubjectKeyService>();
        keys.ResolveSubjectKeysAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success<IReadOnlyList<Guid>>([Guid.CreateVersion7()]));
        keys.DestroyKeyAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        PersonLiveSongs songs = new(
            Substitute.For<IMusicService>(),
            db,
            new SongRequestQueueStore(),
            Substitute.For<IPlaybackRequesterEraser>(),
            new RefusedSongRequestStore(),
            new RemovedSongRequestStore()
        );
        return new(
            db,
            new UnitOfWork(db),
            vault,
            keys,
            consents,
            Substitute.For<ISessionRevocationService>(),
            new RecordingEventBus(),
            [songs],
            new SharedFakeRunOnceGuard(),
            TimeProvider.System,
            NullLogger<ErasureService>.Instance
        );
    }
}
