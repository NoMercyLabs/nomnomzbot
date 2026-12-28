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

using System.Text.Json;
using FluentAssertions;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Infrastructure.Music;

namespace NomNomzBot.Infrastructure.Tests.Music;

/// <summary>
/// The overlay reads the queue with a token that sits in a browser source address. The bot needs to know which
/// person asked for a song, but that address may never show the id of the person.
/// </summary>
public sealed class SongRequesterIdStaysPrivateTests
{
    private static readonly string Channel = "0192a000-0000-7000-8000-0000000ad001";

    [Fact]
    public async Task The_queue_knows_the_person_but_its_json_has_no_person_id()
    {
        MusicTestDbContext db = MusicTestDbContext.New();
        (Guid person, _) = MusicServiceCapacityTests.AddSamOnTwitchAndSamOnKick(db);
        (MusicService sut, RecordingHttpHandler handler) = MusicServiceCapacityTests.Build(
            new MusicConfigDto(true, "auto", 50, 5, true, true, "everyone"),
            database: db
        );
        await MusicServiceCapacityTests.AskAsSamAsync(sut, handler, "t1", "twitch");

        IReadOnlyList<MusicQueueItem> queue = (await sut.GetQueueAsync(Channel)).Queue;
        string json = JsonSerializer.Serialize(queue, JsonSerializerOptions.Web);

        queue.Should().ContainSingle().Which.RequesterUserId.Should().Be(person);
        json.Should().Contain("\"requestedBy\":\"Sam\"");
        json.Should().NotContainEquivalentOf("requesterUserId").And.NotContain(person.ToString());
    }

    [Fact]
    public void The_json_of_the_playing_song_has_no_person_id()
    {
        Guid person = Guid.Parse("0192a000-0000-7000-8000-0000000ad002");
        NowPlaying playing = new(
            "Song",
            "Artist",
            null,
            null,
            200_000,
            1_000,
            true,
            50,
            "Sam",
            "spotify",
            RequesterUserId: person
        );

        string json = JsonSerializer.Serialize(playing, JsonSerializerOptions.Web);

        json.Should().Contain("\"requestedBy\":\"Sam\"");
        json.Should().NotContainEquivalentOf("requesterUserId").And.NotContain(person.ToString());
    }
}
