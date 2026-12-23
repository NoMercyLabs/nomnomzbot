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
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Infrastructure.Tests.Platform.Templating.Helpers.Broadcast;
using NomNomzBot.Infrastructure.Tests.Platform.Templating.Helpers.Composing;
using NomNomzBot.Infrastructure.Tests.Platform.Templating.Helpers.LiveEvents;
using NomNomzBot.Infrastructure.Tests.Platform.Templating.Helpers.Music;
using Record = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Tests.Platform.Templating.Helpers;

/// <summary>
/// A variable that ranks or draws a viewer passes over a person who opted out, for one channel and for every
/// channel. Each case renders the real resolver and reads the exact text.
/// </summary>
public sealed class HiddenViewerVariableTests
{
    private static readonly JsonSerializerOptions CamelCase = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_top_chatter_of_the_hour_is_the_next_person(bool everyChannel)
    {
        await using BroadcastHelperFixture fixture = new();
        fixture.Privacy.OptOut(
            BroadcastHelperFixture.ChannelA,
            BroadcastHelperFixture.ViewerTwoId,
            everyChannel
        );

        (await fixture.RenderAsync("{activity.top.hour}")).Should().Be("ViewerOne");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_hour_with_only_hidden_chatters_prints_as_an_empty_hour(bool everyChannel)
    {
        await using BroadcastHelperFixture fixture = new();
        fixture.Advance(TimeSpan.FromHours(2));
        fixture.Say("ViewerTwo", BroadcastHelperFixture.ViewerTwoId);
        fixture.Privacy.OptOut(
            BroadcastHelperFixture.ChannelA,
            BroadcastHelperFixture.ViewerTwoId,
            everyChannel
        );

        string rendered = await fixture.RenderAsync(
            "{activity.top.hour} {activity.random.recent:5}"
        );

        rendered.Should().Be("{activity.top.hour} {activity.random.recent:5}");
    }

    [Fact]
    public async Task An_account_on_another_platform_with_the_same_id_is_still_named()
    {
        await using BroadcastHelperFixture fixture = new();
        fixture.Advance(TimeSpan.FromHours(2));
        fixture.Say("ViewerTwo", BroadcastHelperFixture.ViewerTwoId);
        fixture.Say("ViewerTwo", BroadcastHelperFixture.ViewerTwoId);
        fixture.Say("KickViewer", BroadcastHelperFixture.ViewerTwoId, "kick");
        fixture.Privacy.OptOut(
            BroadcastHelperFixture.ChannelA,
            BroadcastHelperFixture.ViewerTwoId,
            everyChannel: true
        );

        (await fixture.RenderAsync("{activity.top.hour}")).Should().Be("KickViewer");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_random_recent_chatter_is_never_a_hidden_one(bool everyChannel)
    {
        await using BroadcastHelperFixture fixture = new();
        fixture.Privacy.OptOut(
            BroadcastHelperFixture.ChannelA,
            BroadcastHelperFixture.ViewerTwoId,
            everyChannel
        );

        string rendered = await fixture.RenderAsync(Repeated("{activity.random.recent:1}"));

        rendered.Should().Be(Repeated("ViewerOne"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Todays_top_viewer_and_count_are_the_next_person(bool everyChannel)
    {
        await using BroadcastHelperFixture fixture = new();
        fixture.Privacy.OptOut(
            BroadcastHelperFixture.ChannelA,
            BroadcastHelperFixture.ViewerOneId,
            everyChannel,
            BroadcastHelperFixture.TopViewerTodayUserId
        );

        string rendered = await fixture.RenderAsync(
            "{activity.top.today} {activity.top.today.count}"
        );

        rendered.Should().Be("ViewerTwo 90");
    }

    [Theory]
    [InlineData(false, "{random.chatter}", "ViewerOne")]
    [InlineData(true, "{random.chatter}", "ViewerOne")]
    [InlineData(false, "{random.chatter.mention}", "@ViewerOne")]
    [InlineData(true, "{random.chatter.mention}", "@ViewerOne")]
    [InlineData(false, "[{random.chatter.notMe}]", "[]")]
    [InlineData(true, "[{random.chatter.notMe}]", "[]")]
    public async Task A_random_chatter_is_never_a_hidden_one(
        bool everyChannel,
        string token,
        string expected
    )
    {
        await using ComposingHelperFixture fixture = new();
        fixture.Privacy.OptOut(ComposingHelperFixture.ChannelA, "1002", everyChannel);

        string rendered = await fixture.RenderAsync(
            Repeated(token),
            ComposingHelperFixture.ChannelA
        );

        rendered.Should().Be(Repeated(expected));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_random_user_is_never_a_hidden_one(bool everyChannel)
    {
        await using ComposingHelperFixture fixture = new();
        fixture.Privacy.OptOut(ComposingHelperFixture.ChannelA, "1002", everyChannel);

        for (int draw = 0; draw < 10; draw++)
        {
            string rendered = await fixture.RenderAsync(
                "{random.user}",
                ComposingHelperFixture.ChannelA
            );

            rendered.Should().Be("ViewerOne");
        }
    }

    [Fact]
    public async Task One_render_reads_the_hidden_people_once()
    {
        await using ComposingHelperFixture fixture = new();

        await fixture.RenderAsync(
            "{random.user} {random.chatter} {random.chatter.notMe}",
            ComposingHelperFixture.ChannelA
        );

        fixture.Privacy.Reads.Should().Be(1);
    }

    [Fact]
    public async Task A_count_that_names_nobody_reads_no_hidden_people()
    {
        await using BroadcastHelperFixture fixture = new();

        await fixture.RenderAsync("{activity.chatters.active:10} {activity.messages.hour}");

        fixture.Privacy.Reads.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_top_requester_of_the_stream_is_the_next_person(bool everyChannel)
    {
        await using MusicHelperFixture fixture = new(storedHistory: true);
        StoreRequests(fixture, "2002", 3);
        StoreRequests(fixture, "2003", 2);
        fixture.Privacy.OptOut(MusicHelperFixture.ChannelA, "2002", everyChannel);

        // 2003 has no user row, so the history names the account id.
        (await fixture.RenderAsync("{music.history.topRequester.stream}"))
            .Should()
            .Be("2003 (2)");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_stream_with_only_hidden_requesters_has_no_top_requester(bool everyChannel)
    {
        await using MusicHelperFixture fixture = new(storedHistory: true);
        StoreRequests(fixture, "2002", 3);
        fixture.Privacy.OptOut(MusicHelperFixture.ChannelA, "2002", everyChannel);

        string rendered = await fixture.RenderAsync(
            "{music.history.topRequester.stream} {music.history.count.stream}"
        );

        rendered.Should().Be("{music.history.topRequester.stream} 3");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_hype_train_top_contributor_is_the_next_person(bool everyChannel)
    {
        await using LiveEventsHelperFixture fixture = new();
        fixture.Privacy.OptOut(LiveEventsHelperFixture.ChannelA, "1001", everyChannel);

        (await fixture.RenderAsync("{hypetrain.topContributor}")).Should().Be("ViewerTwo");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_top_predictor_is_the_next_person(bool everyChannel)
    {
        await using PollPredictionHelperFixture fixture = new();
        fixture.Privacy.OptOut(PollPredictionHelperFixture.ChannelA, "1001", everyChannel);

        string rendered = await fixture.RenderAsync(
            "{prediction.topPredictor}",
            PollPredictionHelperFixture.ChannelA
        );

        rendered.Should().Be("ViewerTwo (400)");
    }

    private static string Repeated(string part) => string.Join(' ', Enumerable.Repeat(part, 10));

    private static void StoreRequests(MusicHelperFixture fixture, string accountId, int count) =>
        fixture.Privacy.Save(db =>
        {
            for (int request = 0; request < count; request++)
                db.Records.Add(
                    new Record
                    {
                        BroadcasterId = MusicHelperFixture.ChannelA,
                        RecordType = SongRequestHistory.RecordType,
                        UserId = accountId,
                        CreatedAt = new DateTime(2026, 10, 26, 13, request, 0, DateTimeKind.Utc),
                        Data = JsonSerializer.Serialize(
                            new SongRequestHistory(
                                "spotify:track:" + request,
                                "Song " + request,
                                "Artist A",
                                null,
                                "spotify"
                            ),
                            CamelCase
                        ),
                    }
                );
        });
}
