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
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Runs the GDPR export against the real model with one row of the subject and one of another user in
/// EVERY person-keyed table, and proves each table has a section holding only the subject's row.
/// </summary>
public sealed class ErasureExportEveryTableTests : IDisposable
{
    private static readonly Guid SubjectUser = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid OtherUser = Guid.Parse("00000000-0000-0000-0000-0000000000b2");
    private const string SubjectMarker = "subject-marker";
    private const string OtherMarker = "other-user-marker";

    private readonly SqliteConnection _connection;

    public ErasureExportEveryTableTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        using AppDbContext db = NewDbContext();
        db.Database.EnsureCreated();
        db.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");
    }

    public void Dispose() => _connection.Dispose();

    private AppDbContext NewDbContext()
    {
        ICurrentTenantService tenant = Substitute.For<ICurrentTenantService>();
        return new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options,
            tenant
        );
    }

    private static string PlatformIdOf(Guid userId) =>
        userId == SubjectUser ? "tw-subject" : "tw-other";

    private static string MarkerOf(Guid userId) =>
        userId == SubjectUser ? SubjectMarker : OtherMarker;

    private static object NewRow(IEntityType entityType, Guid person)
    {
        object row = Activator.CreateInstance(entityType.ClrType)!;
        foreach (IProperty property in entityType.GetProperties())
        {
            if (property.PropertyInfo is not { CanWrite: true } info)
                continue;
            Type type = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
            if (PersonDataTables.IsSubjectKey(property) && type == typeof(Guid))
                info.SetValue(row, person);
            else if (PersonDataTables.IsSubjectKey(property) && type == typeof(string))
                info.SetValue(row, PlatformIdOf(person));
            else if (type == typeof(Guid))
                info.SetValue(row, Guid.CreateVersion7());
            else if (type == typeof(string) && property.IsPrimaryKey())
                info.SetValue(row, $"{entityType.GetTableName()}-{MarkerOf(person)}");
            else if (type == typeof(string))
                info.SetValue(row, MarkerOf(person));
            else if (type == typeof(int) && !property.IsPrimaryKey())
                info.SetValue(row, person == SubjectUser ? 1 : 2);
            else if (type == typeof(long) && !property.IsPrimaryKey())
                info.SetValue(row, person == SubjectUser ? 1L : 2L);
        }
        // A platform id belongs to a person together with its platform, so that must be a real one.
        bool hasPlatformId = entityType
            .GetProperties()
            .Any(key => PersonDataTables.IsSubjectKey(key) && key.ClrType == typeof(string));
        if (hasPlatformId)
            PersonDataTables
                .PlatformColumnOf(entityType)
                ?.PropertyInfo?.SetValue(row, AuthEnums.Platform.Twitch);
        return row;
    }

    private async Task SeedAsync(IReadOnlyList<IEntityType> tables)
    {
        await using AppDbContext db = NewDbContext();
        db.Users.Add(NewUser(SubjectUser, "subject"));
        db.Users.Add(NewUser(OtherUser, "other"));
        await db.SaveChangesAsync();
        foreach (IEntityType table in tables)
        foreach (Guid person in new[] { SubjectUser, OtherUser })
        {
            db.Add(NewRow(table, person));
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

    private static User NewUser(Guid id, string name) =>
        new()
        {
            Id = id,
            TwitchUserId = PlatformIdOf(id),
            Username = name,
            UsernameNormalized = name,
            DisplayName = name,
        };

    [Fact]
    public async Task Export_HoldsASectionForEveryPersonKeyedTable_WithOnlyTheSubjectsRows()
    {
        await using AppDbContext reader = NewDbContext();
        IReadOnlyList<IEntityType> tables = PersonDataTables.PersonKeyedTables(reader.Model);
        await SeedAsync(tables);
        ErasureService sut = new(
            reader,
            Substitute.For<IUnitOfWork>(),
            Substitute.For<IIntegrationTokenVault>(),
            Substitute.For<ISubjectKeyService>(),
            Substitute.For<IConsentService>(),
            new RecordingEventBus(),
            TimeProvider.System,
            NullLogger<ErasureService>.Instance
        );

        Result<DataExportDto> result = await sut.RequestExportAsync(
            new(SubjectUser, null, "self_service")
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        JObject document = JObject.Parse(result.Value.Document);
        List<string> missing = tables
            .Select(table => table.GetTableName()!)
            .Where(table => document[PersonDataTables.SectionOf(table)] is not JArray)
            .ToList();
        missing
            .Should()
            .BeEmpty($"the export must carry a section for each of the {tables.Count} tables");
        foreach (IEntityType table in tables)
            ((JArray)document[PersonDataTables.SectionOf(table.GetTableName()!)]!)
                .Should()
                .ContainSingle(
                    $"{table.GetTableName()} holds one row of the subject and one of another user"
                );
        result.Value.Document.Should().NotContain(OtherMarker);
        result.Value.RowsAffected.Should().Be(1 + tables.Count);

        List<string> leakingColumns = document
            .Properties()
            .Where(section => section.Value is JArray)
            .SelectMany(section =>
                section.Value.OfType<JObject>().SelectMany(row => row.Properties())
            )
            .Select(column => column.Name)
            .Where(name =>
                name.EndsWith("UserId", StringComparison.Ordinal)
                || name.Contains("Cipher", StringComparison.Ordinal)
                || name.Contains("Hash", StringComparison.Ordinal)
            )
            .Distinct()
            .ToList();
        leakingColumns
            .Should()
            .BeEmpty("another person's id and every secret column stay out of the export");

        ComplianceAuditLog audit = await reader.ComplianceAuditLogs.SingleAsync();
        audit
            .TablesAffected.Should()
            .Contain(tables.Select(table => table.GetTableName()!), "the audit names every table");
    }
}
