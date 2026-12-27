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
using Microsoft.EntityFrameworkCore.Metadata;
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Supporters.Entities;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Persistence;
using static NomNomzBot.Infrastructure.Tests.Identity.PersonTableRows;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Runs the GDPR export against the real model with one row of the subject and one of another user in
/// EVERY person-keyed table, and proves each table has a section holding only the subject's row.
/// </summary>
public sealed class ErasureExportEveryTableTests : IDisposable
{
    private readonly PersonTableFixture _people = new(checksForeignKeys: false);

    public void Dispose() => _people.Dispose();

    private static string SectionOf(string table) =>
        PersonDataTables.All.Single(entry => entry.Table == table).Section ?? table;

    [Fact]
    public async Task Export_gives_away_neither_the_reporter_nor_how_the_spam_filter_works()
    {
        await _people.SeedAsync([]);
        await using AppDbContext db = _people.NewDbContext();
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

        Result<DataExportDto> export = await PersonTableFixture
            .Service(db)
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
        await _people.SeedAsync([]);
        await using AppDbContext db = _people.NewDbContext();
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

        Result<DataExportDto> export = await PersonTableFixture
            .Service(db)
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
        await using AppDbContext reader = _people.NewDbContext();
        List<IEntityType> tables = PersonTableFixture.KeyedTables(
            reader,
            entry => entry.IsExported
        );
        await _people.SeedAsync(tables);

        Result<DataExportDto> result = await PersonTableFixture
            .Service(reader)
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
