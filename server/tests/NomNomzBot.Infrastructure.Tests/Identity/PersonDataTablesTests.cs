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

using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>Walks the whole database model against the list of tables with data of a person.</summary>
public sealed partial class PersonDataTablesTests : IDisposable
{
    // Their display name is the name of a thing: a plan, a bot server, a computer voice.
    private static readonly string[] TablesWithNamesOfThings =
    [
        "BillingTiers",
        "FederationPeers",
        "TtsVoices",
    ];

    // The channel or platform a row is in, next to columns that name a person.
    private static readonly string[] ChannelColumns =
    [
        "BroadcasterId",
        "ChannelId",
        "OriginBroadcasterId",
        "SourceBroadcasterId",
        "TargetBroadcasterId",
    ];

    private readonly AppDbContext _db = new(
        new DbContextOptionsBuilder<AppDbContext>().UseSqlite("DataSource=:memory:").Options,
        Substitute.For<ICurrentTenantService>()
    );

    public void Dispose() => _db.Dispose();

    [GeneratedRegex(
        "UserId$|PrincipalId$|AdminId$|ActorId$|MemberId$|^SubjectId|Twitch(User)?Id$|AccountIds$"
            + "|User[Nn]ame|UsernameSnapshot|DisplayName|Login$|OwnerKey|ChatterHash|DecidedBy$|ReleasedBy$|BannedChannelId",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex PersonColumn();

    private static bool NamesAPerson(IProperty property) =>
        (Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType) is { } type
        && (type == typeof(Guid) || type == typeof(string))
        && PersonColumn().IsMatch(property.Name);

    private Dictionary<string, List<IProperty>> ColumnsByTable() =>
        _db
            .Model.GetEntityTypes()
            .Where(entityType => entityType.GetTableName() is not null)
            .GroupBy(entityType => entityType.GetTableName()!)
            .ToDictionary(
                group => group.Key,
                group => group.SelectMany(entityType => entityType.GetProperties()).ToList()
            );

    private static bool HasPlatformIdKey(
        PersonTable entry,
        Dictionary<string, List<IProperty>> columns
    ) =>
        columns
            .GetValueOrDefault(entry.Table, [])
            .Any(column => entry.Keys.Contains(column.Name) && column.ClrType == typeof(string));

    [Fact]
    public void Every_table_with_a_person_column_is_on_the_list()
    {
        HashSet<string> listed = [.. PersonDataTables.All.Select(entry => entry.Table)];

        List<string> missing =
        [
            .. ColumnsByTable()
                .Where(table =>
                    !listed.Contains(table.Key) && !TablesWithNamesOfThings.Contains(table.Key)
                )
                .SelectMany(table =>
                    table.Value.Where(NamesAPerson).Select(column => $"{table.Key}.{column.Name}")
                ),
        ];

        missing.Should().BeEmpty("the export and the erasure only reach a table on the list");
    }

    [Fact]
    public void Every_person_column_of_a_listed_table_says_what_it_holds()
    {
        Dictionary<string, List<IProperty>> columns = ColumnsByTable();

        List<string> unnamed =
        [
            .. from entry in PersonDataTables.All
            where entry.IsExported
            from column in columns[entry.Table]
            where
                NamesAPerson(column)
                && !PersonTable.IsSecret(column.Name)
                && !entry
                    .Keys.Concat(entry.Names)
                    .Concat(entry.Texts)
                    .Concat(entry.Withheld)
                    .Contains(column.Name)
            select $"{entry.Table}.{column.Name}",
        ];

        unnamed.Should().BeEmpty("a new column must not slip into the export of someone else");
    }

    [Fact]
    public void Every_table_that_keeps_its_rows_says_why_and_every_other_one_says_nothing()
    {
        PersonDataTables
            .All.Where(entry =>
                (entry.Outcome == ErasureOutcome.Kept) == string.IsNullOrEmpty(entry.KeptBecause)
            )
            .Select(entry => entry.Table)
            .Should()
            .BeEmpty();
    }

    [Fact]
    public void No_foreign_key_stops_the_erasure_of_a_row_the_list_calls_deleted()
    {
        HashSet<string> deleted =
        [
            .. PersonDataTables
                .All.Where(entry => entry.Outcome == ErasureOutcome.Deleted)
                .Select(entry => entry.Table),
        ];

        List<string> blocking =
        [
            .. from entityType in _db.Model.GetEntityTypes()
            from key in entityType.GetForeignKeys()
            where
                deleted.Contains(key.PrincipalEntityType.GetTableName()!)
                && key.DeleteBehavior is not (DeleteBehavior.Cascade or DeleteBehavior.SetNull)
            select $"{entityType.GetTableName()}.{key.Properties[0].Name}",
        ];

        blocking.Should().BeEmpty("the erasure deletes per table and does not look for children");
    }

    [Fact]
    public void The_list_names_only_tables_and_columns_that_exist()
    {
        Dictionary<string, List<IProperty>> columns = ColumnsByTable();

        List<string> unknown =
        [
            .. from entry in PersonDataTables.All
            let known = columns.GetValueOrDefault(entry.Table, []).Select(column => column.Name)
            let named = entry
                .Keys.Concat(entry.Names)
                .Concat(entry.Texts)
                .Concat(entry.Withheld)
                .Concat(entry.LeftByErasure)
                .Concat(entry.AlsoCleared)
                .Append(entry.Channel)
                .Append(entry.OwnId)
                .Append(entry.PlatformParent is null ? entry.Platform : null)
                .Append(HasPlatformIdKey(entry, columns) ? entry.WrittenAt : null)
                .OfType<string>()
            from name in named
            where !known.Contains(name)
            select $"{entry.Table}.{name}",
        ];

        unknown.Should().BeEmpty();
    }

    [Fact]
    public void The_list_marks_the_channel_column_of_every_table_that_has_one()
    {
        Dictionary<string, List<IProperty>> columns = ColumnsByTable();

        List<string> unmarked =
        [
            .. PersonDataTables
                .All.Where(entry =>
                    entry.Channel is null
                    && columns[entry.Table].Any(column => ChannelColumns.Contains(column.Name))
                )
                .Select(entry => entry.Table),
        ];

        unmarked.Should().BeEmpty("the purge of a deleted channel finds its rows through the mark");
    }
}
