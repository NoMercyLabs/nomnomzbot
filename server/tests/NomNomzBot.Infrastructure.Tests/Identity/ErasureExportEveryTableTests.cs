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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Supporters.Entities;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;
using Record = NomNomzBot.Domain.Platform.Entities.Record;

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

    // The generic row of UserIdentities is the person's YouTube account, with the marker as its id.
    private static string AccountIdOf(PersonTable entry, Guid person) =>
        entry.OnlyPlatform switch
        {
            AuthEnums.Platform.YouTube => MarkerOf(person),
            _ => PlatformIdOf(person),
        };

    private static object NewRow(IEntityType entityType, Guid person)
    {
        PersonTable entry = PersonDataTables.Of(entityType);
        object row = Activator.CreateInstance(entityType.ClrType)!;
        foreach (IProperty property in entityType.GetProperties())
        {
            if (property.PropertyInfo is not { CanWrite: true } info)
                continue;
            Type type = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
            bool isKey = entry.Keys.Contains(property.Name);
            if (isKey && type == typeof(Guid))
                info.SetValue(row, person);
            else if (isKey && type == typeof(string))
                info.SetValue(row, AccountIdOf(entry, person));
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
        if (entry is { Platform: { } platform, PlatformParent: null })
            entityType.GetProperty(platform).PropertyInfo!.SetValue(row, AuthEnums.Platform.Twitch);
        switch (row)
        {
            case UserIdentity identity:
                identity.Provider = AuthEnums.Platform.YouTube;
                break;
            case ConsentRecord consent:
                consent.Status = "granted";
                break;
            case RaidWaveMember member:
                member.Wave = new()
                {
                    Id = member.WaveId,
                    BroadcasterId = Guid.CreateVersion7(),
                    Provider = AuthEnums.Platform.Twitch,
                    Trigger = RaidWaveTriggers.Burst,
                };
                break;
            // Only a row that still protects a channel stays, so these three must.
            case ChatMessage line:
                line.Id = Guid.CreateVersion7().ToString();
                line.DeletedAt = DateTime.UtcNow;
                break;
            case SpamDetection detection:
                detection.Outcome = SpamOutcome.DeleteAndQueue;
                break;
            case ViewerReport report:
                report.Status = "open";
                break;
        }
        return row;
    }

    /// <summary>What makes a removed chat line a strike: the record that a moderator removed it.</summary>
    private static Record RemovalOf(ChatMessage line) =>
        new()
        {
            BroadcasterId = line.BroadcasterId,
            RecordType = ChatAuditActionData.RecordType,
            UserId = "moderator",
            Data = ChatAuditActionData.Deletion(line.Id),
        };

    private static List<IEntityType> KeyedTables(AppDbContext db, Func<PersonTable, bool> wanted) =>
        [
            .. PersonDataTables
                .All.Where(entry => entry.Keys.Count > 0 && wanted(entry))
                .Select(entry =>
                    db.Model.GetEntityTypes().First(type => type.GetTableName() == entry.Table)
                ),
        ];

    private static ErasureService Service(AppDbContext db)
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
        return new(
            db,
            new UnitOfWork(db),
            vault,
            keys,
            consents,
            Substitute.For<ISessionRevocationService>(),
            new RecordingEventBus(),
            [
                new PersonLiveSongs(
                    Substitute.For<IMusicService>(),
                    db,
                    new SongRequestQueueStore(),
                    Substitute.For<IPlaybackRequesterEraser>(),
                    new RefusedSongRequestStore()
                ),
            ],
            TimeProvider.System,
            NullLogger<ErasureService>.Instance
        );
    }

    private long CountRows(string table, string column, params string[] values)
    {
        using SqliteCommand command = _connection.CreateCommand();
        command.CommandText =
            $"SELECT COUNT(*) FROM \"{table}\" WHERE "
            + string.Join(" OR ", values.Select((_, index) => $"\"{column}\" LIKE $value{index}"));
        for (int index = 0; index < values.Length; index++)
            command.Parameters.AddWithValue($"$value{index}", $"%{values[index]}%");
        return (long)command.ExecuteScalar()!;
    }

    [Fact]
    public async Task Erasure_reaches_every_table_the_list_calls_erased_and_leaves_nothing_of_the_person_there()
    {
        await using AppDbContext db = NewDbContext();
        List<IEntityType> tables = KeyedTables(db, _ => true);
        await SeedAsync(tables);

        Result<ErasureRequestDto> erased = await Service(db)
            .RequestErasureAsync(new(SubjectUser, null, "self_service", "deployment"));

        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        ComplianceAuditLog audit = await db.ComplianceAuditLogs.SingleAsync();
        audit
            .TablesAffected.Should()
            .BeEquivalentTo(
                tables
                    .Where(table =>
                        PersonDataTables.Of(table)
                            is { Outcome: ErasureOutcome.Deleted }
                                or { ErasedBy: nameof(ErasureService) }
                        || PersonTableEraser.ColumnsOf(table).Count > 0
                    )
                    .Select(table => table.GetTableName()!)
                    .Concat(["Users", "CryptoKeys"]),
                "the erasure and the list name the same tables"
            );
        tables
            .Where(table => PersonDataTables.Of(table).Outcome == ErasureOutcome.Deleted)
            .Where(table => CountOf(table, SubjectUser) > 0)
            .Select(table => table.GetTableName())
            .Should()
            .BeEmpty("the list says these rows go");
        tables
            .Where(table =>
                PersonDataTables.Of(table)
                    is { Outcome: ErasureOutcome.Kept, KeptBecause: not null }
                && CountOf(table, SubjectUser) == 0
            )
            .Select(table => table.GetTableName())
            .Should()
            .BeEmpty("a ban must not go away with an erasure");
        List<string> stillHeld =
        [
            .. from table in tables
            let entry = PersonDataTables.Of(table)
            from column in entry.Names.Concat(entry.Texts).Concat(entry.Keys)
            where
                !entry.LeftByErasure.Contains(column)
                && !(entry.Outcome == ErasureOutcome.Kept && entry.Keys.Contains(column))
                && table.GetProperty(column).ClrType == typeof(string)
                && CountRows(entry.Table, column, SubjectMarker, PlatformIdOf(SubjectUser)) > 0
            select $"{entry.Table}.{column}",
        ];
        stillHeld.Should().BeEmpty();
        tables
            .Where(table => CountOf(table, OtherUser) == 0)
            .Select(table => table.GetTableName())
            .Should()
            .BeEmpty("the other person keeps every row");
    }

    private long CountOf(IEntityType table, Guid person)
    {
        PersonTable entry = PersonDataTables.Of(table);
        bool isAccountId = table.GetProperty(entry.Keys[0]).ClrType == typeof(string);
        string value = isAccountId ? AccountIdOf(entry, person) : person.ToString();
        return CountRows(entry.Table, entry.Keys[0], value);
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
            object row = NewRow(table, person);
            db.Add(row);
            if (row is ChatMessage line)
                db.Add(RemovalOf(line));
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

    private static string SectionOf(string table) =>
        PersonDataTables.All.Single(entry => entry.Table == table).Section ?? table;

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
    public async Task Export_gives_away_neither_the_reporter_nor_how_the_spam_filter_works()
    {
        await SeedAsync([]);
        await using AppDbContext db = NewDbContext();
        db.AddRange(
            new ViewerReport
            {
                ReportedUserId = SubjectUser,
                ReportedTwitchUserId = PlatformIdOf(SubjectUser),
                ReporterUserId = OtherUser,
                Reason = "reporter's words",
                Status = "open",
            },
            new SpamDetection
            {
                SubjectPlatformUserId = PlatformIdOf(SubjectUser),
                Provider = AuthEnums.Platform.Twitch,
                MessageText = "own spam line",
                Skeleton = "matched-form",
                Signals = "fired-signal",
                Reason = "reason for the viewer",
            }
        );
        await db.SaveChangesAsync();

        Result<DataExportDto> export = await Service(db)
            .RequestExportAsync(new(SubjectUser, null, "self_service"));

        JObject document = JObject.Parse(export.Value.Document);
        JToken report = document["ViewerReports"].Should().ContainSingle().Subject;
        report["Status"]?.ToString().Should().Be("open");
        JToken detection = document["SpamDetections"].Should().ContainSingle().Subject;
        detection["MessageText"]?.ToString().Should().Be("own spam line");
        detection["Reason"]?.ToString().Should().Be("reason for the viewer");
        detection["Outcome"].Should().NotBeNull();
        export
            .Value.Document.Should()
            .NotContainAny(
                "reporter's words",
                OtherUser.ToString(),
                PlatformIdOf(OtherUser),
                "matched-form",
                "fired-signal"
            );
    }

    [Fact]
    public async Task Export_names_nobody_else_and_no_secret_in_the_moderation_and_pipeline_rows()
    {
        const string stranger = "stranger-name";
        const string channelToken = "kofi-verification-value";
        string account = PlatformIdOf(SubjectUser);
        await SeedAsync([]);
        await using AppDbContext db = NewDbContext();
        db.AddRange(
            new SpamDetection
            {
                SubjectPlatformUserId = account,
                Provider = AuthEnums.Platform.Twitch,
                MessageText = "own spam line",
                OverturnedByUserId = OtherUser,
                ConfirmedByUserId = OtherUser,
            },
            new UnbanAppeal
            {
                TwitchRequestId = "own-request",
                RequesterTwitchId = account,
                Text = "own appeal",
            },
            new UnbanAppeal
            {
                TwitchRequestId = "other-request",
                RequesterTwitchId = PlatformIdOf(OtherUser),
                Text = stranger,
            },
            new RaidAssessment
            {
                RaiderTwitchUserId = account,
                RaiderLogin = "own-raid",
                RaiderDisplayName = "own-raid",
            },
            new RaidAssessment
            {
                RaiderTwitchUserId = PlatformIdOf(OtherUser),
                RaiderLogin = stranger,
                RaiderDisplayName = stranger,
            },
            new PipelineExecution
            {
                TriggeredByUserId = SubjectUser,
                TriggerKind = "own-run",
                Status = "failed",
                ErrorMessage = $"{stranger} could not be reached",
                StepLogsJson = $$"""[{"said":"{{stranger}}"}]""",
            },
            new PipelineRunState
            {
                TriggeredByUserId = SubjectUser,
                TriggeredByDisplayName = "own-wait",
                Status = "suspended",
                VariablesJson = $$"""{"target":"{{stranger}}"}""",
                CursorJson = $$"""{"target":"{{stranger}}"}""",
                DefinitionJson = $$"""{"target":"{{stranger}}"}""",
            },
            new SupporterEvent
            {
                SupporterUserId = SubjectUser,
                SourceKey = "kofi",
                Kind = "tip",
                SupporterDisplayName = "own-tip",
                MessageText = "own tip words",
                ProviderTransactionId = "transaction",
                PayloadJson = $$"""{"verification_token":"{{channelToken}}"}""",
            }
        );
        await db.SaveChangesAsync();

        Result<DataExportDto> export = await Service(db)
            .RequestExportAsync(new(SubjectUser, null, "self_service"));

        export
            .Value.Document.Should()
            .ContainAll(
                "own spam line",
                "own appeal",
                "own-raid",
                "own-run",
                "own-wait",
                "own tip words"
            )
            .And.NotContainAny(stranger, channelToken, OtherUser.ToString());
    }

    [Fact]
    public async Task Export_HoldsASectionForEveryPersonKeyedTable_WithOnlyTheSubjectsRows()
    {
        await using AppDbContext reader = NewDbContext();
        List<IEntityType> tables = KeyedTables(reader, entry => entry.IsExported);
        await SeedAsync(tables);

        Result<DataExportDto> result = await Service(reader)
            .RequestExportAsync(new(SubjectUser, null, "self_service"));

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        JObject document = JObject.Parse(result.Value.Document);
        List<string> missing = tables
            .Select(table => table.GetTableName()!)
            .Where(table => document[SectionOf(table)] is not JArray)
            .ToList();
        missing
            .Should()
            .BeEmpty($"the export must carry a section for each of the {tables.Count} tables");
        foreach (IEntityType table in tables)
            ((JArray)document[SectionOf(table.GetTableName()!)]!)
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
            // TokenExpiry is the date a connected service has to be renewed, not a token.
            .Where(name =>
                (name.EndsWith("UserId", StringComparison.Ordinal) && name != "ProviderUserId")
                || (PersonTable.IsSecret(name) && name != "TokenExpiry")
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
