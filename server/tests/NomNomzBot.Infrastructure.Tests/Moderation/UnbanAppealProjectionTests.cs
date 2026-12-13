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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Enums;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Moderation.EventHandlers;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>An import or rebuild folds the journaled appeal into the table without judging it again.</summary>
public sealed class UnbanAppealProjectionTests : IDisposable
{
    private static readonly Guid Channel = Guid.Parse("0199c000-0000-7000-8000-0000000000e2");

    private readonly SqliteConnection _connection;

    public UnbanAppealProjectionTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        using AppDbContext db = NewDb();
        db.Database.EnsureCreated();
        db.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");
    }

    public void Dispose() => _connection.Dispose();

    private AppDbContext NewDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);

    private static EventRecord Journaled(string requestId, string text) =>
        new(
            Id: 1,
            EventId: Guid.NewGuid(),
            BroadcasterId: Channel,
            StreamPosition: 1,
            EventType: nameof(UnbanRequestCreatedEvent),
            EventVersion: 1,
            Source: "domain",
            PayloadJson: $$"""
            {"RequestId":"{{requestId}}","UserId":"7002","UserDisplayName":"BannedBea","UserLogin":"bannedbea","Text":"{{text}}"}
            """,
            PayloadIsEncrypted: false,
            SubjectKeyId: null,
            CorrelationId: null,
            CausationId: null,
            ActorUserId: null,
            ActorExternalUserId: null,
            ActorProvider: null,
            MetadataJson: "{}",
            OccurredAt: DateTime.UtcNow,
            RecordedAt: DateTime.UtcNow
        );

    private async Task ApplyAsync(EventRecord record)
    {
        await using AppDbContext db = NewDb();
        await new UnbanAppealProjection(db).ApplyAsync(record);
    }

    [Fact]
    public async Task Replaying_the_event_creates_the_row_with_no_verdict()
    {
        await ApplyAsync(Journaled("req-r1", "please unban me"));

        await using AppDbContext read = NewDb();
        UnbanAppeal row = await read.UnbanAppeals.SingleAsync();
        row.BroadcasterId.Should().Be(Channel);
        row.TwitchRequestId.Should().Be("req-r1");
        row.RequesterTwitchId.Should().Be("7002");
        row.RequesterLogin.Should().Be("bannedbea");
        row.Text.Should().Be("please unban me");
        row.Verdict.Should().Be(UnbanAppealVerdict.None);
    }

    [Fact]
    public async Task Applying_the_event_twice_keeps_one_row()
    {
        await ApplyAsync(Journaled("req-r2", "please unban me"));
        await ApplyAsync(Journaled("req-r2", "please unban me"));

        await using AppDbContext read = NewDb();
        (await read.UnbanAppeals.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task A_row_the_live_handler_judged_keeps_its_verdict()
    {
        await using (AppDbContext db = NewDb())
        {
            db.UnbanAppeals.Add(
                new UnbanAppeal
                {
                    BroadcasterId = Channel,
                    TwitchRequestId = "req-r3",
                    RequesterTwitchId = "7002",
                    RequesterLogin = "bannedbea",
                    Text = "buy viewers",
                    Verdict = UnbanAppealVerdict.Spam,
                    VerdictReason = "selling an audience",
                }
            );
            await db.SaveChangesAsync();
        }

        await ApplyAsync(Journaled("req-r3", "buy viewers"));

        await using AppDbContext read = NewDb();
        UnbanAppeal row = await read.UnbanAppeals.SingleAsync();
        row.Verdict.Should().Be(UnbanAppealVerdict.Spam);
        row.VerdictReason.Should().Be("selling an audience");
    }

    [Fact]
    public async Task The_live_handler_judges_a_row_the_projection_made_first()
    {
        await ApplyAsync(Journaled("req-r4", "please unban me"));
        ISpamDefenseService spam = Substitute.For<ISpamDefenseService>();
        spam.EvaluateAsync(Arg.Any<SpamEvaluationRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                new SpamEvaluationResult(
                    new NomNomzBot.Domain.Moderation.SpamDefense.SpamDecision(
                        NomNomzBot.Domain.Moderation.SpamDefense.SpamOutcome.None,
                        NomNomzBot.Domain.Moderation.SpamDefense.SpamOutcome.DeleteAndQueue,
                        true,
                        "advert"
                    ),
                    NomNomzBot.Domain.Moderation.SpamDefense.SpamConfidence.High,
                    default,
                    [],
                    null,
                    "x",
                    null!
                )
            );

        await using (AppDbContext db = NewDb())
        {
            await new UnbanAppealSpamVerdictHandler(
                db,
                spam,
                NullLogger<UnbanAppealSpamVerdictHandler>.Instance
            ).HandleAsync(
                new UnbanRequestCreatedEvent
                {
                    BroadcasterId = Channel,
                    RequestId = "req-r4",
                    UserId = "7002",
                    UserDisplayName = "BannedBea",
                    UserLogin = "bannedbea",
                    Text = "please unban me",
                },
                CancellationToken.None
            );
        }

        await using AppDbContext read = NewDb();
        UnbanAppeal row = await read.UnbanAppeals.SingleAsync();
        row.Verdict.Should().Be(UnbanAppealVerdict.Spam);
    }
}
