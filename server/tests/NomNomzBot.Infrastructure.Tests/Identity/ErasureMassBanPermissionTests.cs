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
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Infrastructure.Platform.Persistence;
using static NomNomzBot.Infrastructure.Tests.Identity.PersonTableRows;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// A moderator's note that a streamer allowed shared ban lists belongs to two people: the moderator who wrote it and
/// the streamer it names.
/// </summary>
public sealed class ErasureMassBanPermissionTests : IDisposable
{
    private const string Table = "ModeratorMassBanOptIns";
    private const string Note = "asked in Discord";
    private const string StrangerId = "tw-stranger";

    private readonly PersonTableFixture _people = new(checksForeignKeys: false);

    public void Dispose() => _people.Dispose();

    [Fact]
    public async Task The_export_of_the_moderator_shows_the_channel_name_and_the_note()
    {
        await using AppDbContext db = await SeedAsync(
            Permission(SubjectUser, StrangerId, "streamer"),
            Permission(OtherUser, StrangerId, "not_theirs")
        );

        Result<DataExportDto> export = await PersonTableFixture
            .Service(db)
            .RequestExportAsync(new(SubjectUser, null, "self_service"));

        JToken row = JObject.Parse(export.Value.Document)[Table].Should().ContainSingle().Subject;
        row["BroadcasterLogin"]?.ToString().Should().Be("streamer");
        row["Note"]?.ToString().Should().Be(Note);
        export.Value.Document.Should().NotContainAny(StrangerId, OtherUser.ToString());
    }

    [Fact]
    public async Task The_erasure_of_the_moderator_deletes_their_notes_and_no_other()
    {
        await using AppDbContext db = await SeedAsync(
            Permission(SubjectUser, StrangerId, "streamer"),
            Permission(OtherUser, StrangerId, "stays")
        );

        await EraseSubjectAsync(db);

        (await ChannelsLeftAsync(db)).Should().Equal("stays");
    }

    [Fact]
    public async Task The_erasure_of_the_streamer_deletes_the_note_that_names_them_and_no_other()
    {
        await using AppDbContext db = await SeedAsync(
            Permission(OtherUser, PlatformIdOf(SubjectUser), "streamer"),
            Permission(OtherUser, StrangerId, "stays")
        );

        await EraseSubjectAsync(db);

        (await ChannelsLeftAsync(db)).Should().Equal("stays");
    }

    private async Task<AppDbContext> SeedAsync(params ModeratorMassBanOptIn[] permissions)
    {
        await _people.SeedAsync([]);
        AppDbContext db = _people.NewDbContext();
        db.ModeratorMassBanOptIns.AddRange(permissions);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return db;
    }

    private static ModeratorMassBanOptIn Permission(
        Guid moderator,
        string streamerId,
        string streamerLogin
    ) =>
        new()
        {
            OperatorUserId = moderator,
            BroadcasterTwitchId = streamerId,
            BroadcasterLogin = streamerLogin,
            Note = Note,
            RecordedAt = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc),
        };

    private static async Task EraseSubjectAsync(AppDbContext db)
    {
        Result<ErasureRequestDto> erased = await PersonTableFixture
            .Service(db)
            .RequestErasureAsync(new(SubjectUser, null, "self_service", "deployment"));
        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
    }

    private static Task<List<string>> ChannelsLeftAsync(AppDbContext db) =>
        db
            .ModeratorMassBanOptIns.AsNoTracking()
            .Select(permission => permission.BroadcasterLogin)
            .ToListAsync();
}
