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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Music.Playback;
using static NomNomzBot.Infrastructure.Tests.Music.PlaybackDirectorTestKit;

namespace NomNomzBot.Infrastructure.Tests.Music;

public sealed partial class PlaybackDirectorTests
{
    private sealed class Rig
    {
        public Rig(FairQueue<PlaybackItem>? fairQueue = null)
        {
            Queue = fairQueue is null ? new() : new(fairQueue);
            Clock = NewClock();
            Director = new(Channel, [Spotify, YouTube], Queue, Clock, Bus);
        }

        public FakeEngine Spotify { get; } = new(EngineKind.Spotify);

        public FakeEngine YouTube { get; } = new(EngineKind.YouTube);

        public FairPlaybackQueue Queue { get; }

        public RecordingBus Bus { get; } = new();

        public FakeTimeProvider Clock { get; }

        public PlaybackDirector Director { get; }

        public List<PlaybackTransitionedEvent> Journal =>
            [.. Bus.Published.OfType<PlaybackTransitionedEvent>()];

        public List<string> QueueIds => [.. Queue.Snapshot.Select(i => i.Id)];

        public async Task Request(PlaybackItem item)
        {
            Queue.Enqueue(item);
            await Director.HandleAsync(new RequestAdded());
        }

        public Task Plays(FakeEngine engine, PlaybackItem item) =>
            engine.EmitAsync(new EngineReport(engine.Kind, item.Uri, true, 1_000, item.DurationMs));

        /// <summary>The engine reports the item 10 s before its end: the next Spotify request lines up now.</summary>
        public Task NearsEnd(FakeEngine engine, PlaybackItem item) =>
            engine.EmitAsync(
                new EngineReport(
                    engine.Kind,
                    item.Uri,
                    true,
                    item.DurationMs - 10_000,
                    item.DurationMs
                )
            );

        public FakeEngine Engine(EngineKind kind) => kind == EngineKind.Spotify ? Spotify : YouTube;

        public FakeEngine Other(EngineKind kind) => kind == EngineKind.Spotify ? YouTube : Spotify;

        public Task Paused(
            FakeEngine engine,
            string uri,
            int progressMs,
            int durationMs = 200_000
        ) => engine.EmitAsync(new EngineReport(engine.Kind, uri, false, progressMs, durationMs));

        /// <summary>Requests an item on the engine and lets that engine report it as playing.</summary>
        public async Task<PlaybackItem> StartPlaying(EngineKind kind, string id = "a")
        {
            PlaybackItem item = Item(id, kind, owner: $"owner-{id}");
            await Request(item);
            await Plays(Engine(kind), item);
            return item;
        }

        public Task Ends(FakeEngine engine, PlaybackItem item) =>
            engine.EmitAsync(new TrackEnded(engine.Kind, item.Uri));

        public Task OwnerPlays(
            FakeEngine engine,
            string uri,
            int progressMs,
            int durationMs = 200_000
        ) => engine.EmitAsync(new EngineReport(engine.Kind, uri, true, progressMs, durationMs));
    }

    [Fact]
    public async Task Row1_ReportOfQueuedNonHeadItem_RemovesOnlyThatRowAndLinesUpTheFirstSpotifyItem()
    {
        Rig rig = new();
        List<PlaybackItem> items = [];
        for (int n = 1; n <= 16; n++)
            items.Add(Item($"i{n}", owner: $"user{n}"));
        foreach (PlaybackItem item in items)
            rig.Queue.Enqueue(item);

        await rig.Plays(rig.Spotify, items[15]);
        await rig.NearsEnd(rig.Spotify, items[15]);

        rig.QueueIds.Should().Equal(Enumerable.Range(1, 15).Select(n => $"i{n}"));
        rig.Director.State.Kind.Should().Be(PlaybackStateKind.Playing);
        rig.Director.State.Engine.Should().Be(EngineKind.Spotify);
        rig.Director.State.Item!.Id.Should().Be("i16");
        rig.Director.LastPlayed!.Id.Should().Be("i16");
        rig.Spotify.Calls.Should().Equal(new EngineCall("QueueNext", "i1"));
        rig.YouTube.Calls.Should().BeEmpty();
        List<PlaybackTransitionedEvent> journal = rig.Journal;
        journal.Select(e => e.Reason).Should().Equal("played_out_of_order", "lined_up");
        journal[0].QueueItemId.Should().Be("i16");
        journal[0].BroadcasterId.Should().Be(Channel);
        journal[1].QueueItemId.Should().Be("i1");
    }

    [Fact]
    public async Task QueuedRowPlayingOnTheOtherEngine_WhileOwnerMusicPlays_IsRemovedNotSilenced()
    {
        Rig rig = new();
        PlaybackItem row = Item("y1", EngineKind.YouTube, owner: "yara");
        rig.Queue.Enqueue(row);
        await rig.OwnerPlays(rig.Spotify, "spotify:track:owner", 1_000);
        rig.Director.State.Should().Be(PlaybackState.Playing(EngineKind.Spotify, null));

        await rig.Plays(rig.YouTube, row);

        rig.QueueIds.Should().BeEmpty();
        rig.Director.State.Should().Be(PlaybackState.Playing(EngineKind.YouTube, row));
        rig.Director.LastPlayed!.Id.Should().Be("y1");
        rig.Journal.Last().Reason.Should().Be("played_externally");
        rig.Spotify.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Row2_IdleWithHead_StartsTheHeadOnItsEngineExactlyOnce()
    {
        Rig rig = new();
        PlaybackItem head = Item("a");

        await rig.Request(head);

        rig.Spotify.Calls.Should().Equal(new EngineCall("Start", "a"));
        rig.YouTube.Calls.Should().BeEmpty();
        rig.Director.State.Should().Be(PlaybackState.Starting(EngineKind.Spotify, head));
        rig.QueueIds.Should().Equal("a");
        PlaybackTransitionedEvent only = rig.Journal.Should().ContainSingle().Subject;
        (only.From, only.To, only.Input, only.Reason)
            .Should()
            .Be(("Idle", "Starting", "RequestAdded", "start_head"));
    }

    [Fact]
    public async Task Starting_ThenEngineReportsTheItem_PlaysItRemovesOnlyThatRowAndLinesUpTheNextSpotifyItem()
    {
        Rig rig = new();
        PlaybackItem a = Item("a", owner: "alice");
        PlaybackItem b = Item("b", owner: "bob");
        await rig.Request(a);
        rig.Queue.Enqueue(b);

        await rig.Plays(rig.Spotify, a);
        await rig.NearsEnd(rig.Spotify, a);

        rig.Director.State.Should().Be(PlaybackState.Playing(EngineKind.Spotify, a));
        rig.QueueIds.Should().Equal("b");
        rig.Director.LastPlayed!.Id.Should().Be("a");
        rig.Spotify.Calls.Should()
            .Equal(new EngineCall("Start", "a"), new EngineCall("QueueNext", "b"));
        rig.Journal.Select(e => e.Reason).Should().Equal("start_head", "started", "lined_up");
    }

    [Fact]
    public async Task Row16_StartSentAndNoReportIn10Seconds_BlocksAndKeepsTheHead()
    {
        Rig rig = new();
        PlaybackItem a = Item("a");
        await rig.Request(a);

        rig.Clock.Advance(TimeSpan.FromSeconds(9.9));
        await rig.Director.CheckDeadlinesAsync();
        rig.Director.State.Kind.Should().Be(PlaybackStateKind.Starting);

        rig.Clock.Advance(TimeSpan.FromSeconds(0.1));
        await rig.Director.CheckDeadlinesAsync();

        rig.Director.State.Should().Be(PlaybackState.Blocked("did not start"));
        rig.QueueIds.Should().Equal("a");
        rig.Spotify.Calls.Should().Equal(new EngineCall("Start", "a"));
        rig.Journal.Last().Reason.Should().Be("start_timeout");
        rig.Director.LastPlayed.Should().BeNull();
    }

    [Fact]
    public async Task Starting_WhenTheEngineRefusesTheStart_BlocksWithItsReasonAndKeepsTheHead()
    {
        Rig rig = new();
        rig.Spotify.StartResult = EngineStartResult.Refused("token dead");

        await rig.Request(Item("a"));

        rig.Director.State.Should().Be(PlaybackState.Blocked("token dead"));
        rig.QueueIds.Should().Equal("a");
    }

    [Fact]
    public async Task Row17_OwnerPicksANonQueueTrackWhileAnItemPlays_BecomesOwnerMusicAndKeepsTheHead()
    {
        Rig rig = new();
        PlaybackItem a = Item("a", owner: "alice");
        PlaybackItem b = Item("b", owner: "bob");
        await rig.Request(a);
        rig.Queue.Enqueue(b);
        await rig.Plays(rig.Spotify, a);
        await rig.NearsEnd(rig.Spotify, a);

        await rig.OwnerPlays(rig.Spotify, "spotify:track:owner-pick", 500);

        rig.Director.State.Should().Be(PlaybackState.Playing(EngineKind.Spotify, null));
        rig.QueueIds.Should().Equal("b");
        rig.Spotify.Calls.Should()
            .Equal(new EngineCall("Start", "a"), new EngineCall("QueueNext", "b"));
        rig.Journal.Select(e => e.Reason)
            .Should()
            .Equal("start_head", "started", "lined_up", "owner_music");
    }

    [Fact]
    public async Task Idle_OwnerMusicPlays_BecomesPlayingWithoutAnItem()
    {
        Rig rig = new();

        await rig.OwnerPlays(rig.Spotify, "spotify:track:mine", 10_000);

        rig.Director.State.Should().Be(PlaybackState.Playing(EngineKind.Spotify, null));
        rig.Spotify.Calls.Should().BeEmpty();
        rig.Journal.Should().ContainSingle().Which.Reason.Should().Be("owner_music");
    }

    [Fact]
    public async Task OwnerMusicReportThatChangesNothing_IsNotJournaled()
    {
        Rig rig = new();
        await rig.OwnerPlays(rig.Spotify, "spotify:track:mine", 10_000);

        await rig.OwnerPlays(rig.Spotify, "spotify:track:mine", 15_000);
        await rig.OwnerPlays(rig.Spotify, "spotify:track:mine", 20_000);

        rig.Journal.Should().ContainSingle();
    }

    [Fact]
    public async Task PlayingOwnerMusic_ARequest_IsLinedUpNearTheSongsEndAndTheOwnerSongPlaysToItsEnd()
    {
        Rig rig = new();
        await rig.OwnerPlays(rig.Spotify, "spotify:track:mine", 100_000);
        PlaybackItem head = Item("a");

        await rig.Request(head);

        rig.Director.State.Should().Be(PlaybackState.Playing(EngineKind.Spotify, null));
        rig.Spotify.Calls.Should().BeEmpty("most of the owner's song is left");
        rig.Journal.Select(e => e.Reason).Should().Equal("owner_music", "waiting_for_track_end");

        await rig.OwnerPlays(rig.Spotify, "spotify:track:mine", 186_000);

        rig.Spotify.Calls.Should().Equal(new EngineCall("QueueNext", "a"));
        rig.Journal.Last().Reason.Should().Be("lined_up");

        await rig.OwnerPlays(rig.Spotify, "spotify:track:mine", 199_000);

        rig.Spotify.Calls.Should()
            .Equal([new EngineCall("QueueNext", "a")], "nothing cuts the song");
        rig.Director.State.Should().Be(PlaybackState.Playing(EngineKind.Spotify, null));
        rig.QueueIds.Should().Equal("a");

        await rig.Plays(rig.Spotify, head);

        rig.Director.State.Should().Be(PlaybackState.Playing(EngineKind.Spotify, head));
        rig.QueueIds.Should().BeEmpty();
        rig.Spotify.Calls.Should().Equal(new EngineCall("QueueNext", "a"));
    }

    [Fact]
    public async Task Row12_YouTubeItemEndsWithEmptyQueue_ResumesSpotifyOwnerMusicExactlyOnce()
    {
        Rig rig = new();
        await rig.OwnerPlays(rig.Spotify, OwnTrack, 195_000);
        PlaybackItem yt = Item("y1", EngineKind.YouTube);
        await rig.Request(yt);
        rig.Spotify.Calls.Should().BeEmpty("the owner's song plays to its end");
        rig.YouTube.Calls.Should().BeEmpty();

        await SpotifyMovesOn(rig, OwnTrack, OwnNextTrack);
        await YouTubeTakesOver(rig, OwnNextTrack, yt);
        await rig.YouTube.EmitAsync(new TrackEnding(EngineKind.YouTube, yt.Uri));
        await rig.Ends(rig.YouTube, yt);

        rig.Spotify.Calls.Should()
            .Equal(new EngineCall("Stop"), new EngineCall("Seek", "0"), new EngineCall("Resume"));
        rig.YouTube.Calls.Should().Equal(new EngineCall("Start", "y1"));
        rig.Director.State.Should().Be(PlaybackState.Playing(EngineKind.Spotify, null));
        rig.QueueIds.Should().BeEmpty();
        Trail(rig)
            .Should()
            .ContainInOrder(
                "youtube_takeover y1",
                "started y1",
                "spotify_resumed",
                "youtube_finished y1"
            );

        await rig.Ends(rig.YouTube, yt);
        rig.Spotify.Calls.Count(c => c.Name == "Resume").Should().Be(1);
    }

    [Fact]
    public async Task Row13_SpotifyOwnerMusicWasPaused_NoResumeAfterTheYouTubeItemEnds()
    {
        Rig rig = new();
        await rig.Spotify.EmitAsync(
            new EngineReport(EngineKind.Spotify, "spotify:track:mine", true, 100_000, 200_000)
        );
        await rig.Spotify.EmitAsync(
            new EngineReport(EngineKind.Spotify, "spotify:track:mine", false, 195_000, 200_000)
        );
        PlaybackItem yt = Item("y1", EngineKind.YouTube);
        await rig.Request(yt);
        await rig.Plays(rig.YouTube, yt);

        await rig.Ends(rig.YouTube, yt);

        rig.Spotify.Calls.Should().NotContain(c => c.Name == "Resume");
        rig.Director.State.Should().Be(PlaybackState.Idle);
        rig.Journal.Last().Reason.Should().Be("queue_empty");
    }

    [Fact]
    public async Task TrackEndedWithEmptyQueueAndNoOwnerMusic_GoesIdleWithNoEngineCall()
    {
        Rig rig = new();
        PlaybackItem a = Item("a");
        await rig.Request(a);
        await rig.Plays(rig.Spotify, a);

        await rig.Ends(rig.Spotify, a);

        rig.Director.State.Should().Be(PlaybackState.Idle);
        rig.Spotify.Calls.Should().Equal(new EngineCall("Start", "a"));
        rig.YouTube.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Row23_EngineSwitchAtTrackEnd_PausesSpotifysNextSongForTheVideoAndResumesThatSongAfter()
    {
        Rig rig = new();
        PlaybackItem a = Item("A", EngineKind.Spotify, "user1");
        PlaybackItem b = Item("B", EngineKind.YouTube, "user2");
        PlaybackItem c = Item("C", EngineKind.Spotify, "user1");
        rig.Queue.Enqueue(a);
        rig.Queue.Enqueue(c);
        rig.Queue.Enqueue(b);
        rig.QueueIds.Should().Equal("A", "B", "C");
        await rig.Director.HandleAsync(new RequestAdded());
        await rig.Plays(rig.Spotify, a);
        await rig.NearsEnd(rig.Spotify, a);

        rig.Spotify.Calls.Should()
            .Equal(new EngineCall("Start", "A"), new EngineCall("QueueNext", "C"));

        await SpotifyMovesOn(rig, a.Uri, c.Uri);
        await YouTubeTakesOver(rig, c.Uri, b);

        rig.YouTube.Calls.Should().Equal(new EngineCall("Start", "B"));
        rig.Director.State.Should().Be(PlaybackState.Playing(EngineKind.YouTube, b));
        rig.QueueIds.Should().Equal("C");

        await EndsWithSpotifyBack(rig, b, c);

        rig.Spotify.Calls.Should()
            .Equal(
                new EngineCall("Start", "A"),
                new EngineCall("QueueNext", "C"),
                new EngineCall("Stop"),
                new EngineCall("Seek", "0"),
                new EngineCall("Resume")
            );
        rig.YouTube.Calls.Should().Equal(new EngineCall("Start", "B"));
        rig.Director.State.Should().Be(PlaybackState.Playing(EngineKind.Spotify, c));
        rig.QueueIds.Should().BeEmpty();
        Trail(rig)
            .Should()
            .ContainInOrder(
                "start_head A",
                "started A",
                "lined_up C",
                "youtube_takeover B",
                "started B",
                "spotify_resumed",
                "played_externally C",
                "youtube_finished B"
            );
    }

    [Fact]
    public async Task Row24_StopNotConfirmed_StartsAfterTwoSecondsAndJournalsStopUnconfirmed()
    {
        Rig rig = new();
        await rig.OwnerPlays(rig.Spotify, OwnTrack, 195_000);
        PlaybackItem yt = Item("y1", EngineKind.YouTube);
        await rig.Request(yt);

        await SpotifyMovesOn(rig, OwnTrack, OwnNextTrack);

        rig.Spotify.Calls.Should().Equal(new EngineCall("Stop"), new EngineCall("Seek", "0"));
        rig.YouTube.Calls.Should().BeEmpty();
        rig.Director.State.Should().Be(PlaybackState.Starting(EngineKind.YouTube, yt));

        rig.Clock.Advance(TimeSpan.FromSeconds(1.9));
        await rig.Director.CheckDeadlinesAsync();
        rig.YouTube.Calls.Should().BeEmpty();

        rig.Clock.Advance(TimeSpan.FromSeconds(0.1));
        await rig.Director.CheckDeadlinesAsync();

        rig.YouTube.Calls.Should().Equal(new EngineCall("Start", "y1"));
        rig.Journal.Select(e => e.Reason).Should().Contain("stop_unconfirmed");
        rig.Director.State.Should().Be(PlaybackState.Starting(EngineKind.YouTube, yt));

        rig.Clock.Advance(TimeSpan.FromSeconds(10));
        await rig.Director.CheckDeadlinesAsync();
        rig.Director.State.Should()
            .Be(PlaybackState.Playing(EngineKind.Spotify, null), "the paused owner music plays on");
        rig.Spotify.Calls.Should()
            .Equal(new EngineCall("Stop"), new EngineCall("Seek", "0"), new EngineCall("Resume"));
        rig.QueueIds.Should().Equal("y1");
    }

    [Fact]
    public async Task EngineSwitch_OldEngineConfirmsPaused_StartsAtOnceWithoutStopUnconfirmed()
    {
        Rig rig = new();
        await rig.OwnerPlays(rig.Spotify, OwnTrack, 195_000);
        PlaybackItem yt = Item("y1", EngineKind.YouTube);
        await rig.Request(yt);
        await SpotifyMovesOn(rig, OwnTrack, OwnNextTrack);

        await rig.Paused(rig.Spotify, OwnNextTrack, 0);

        rig.YouTube.Calls.Should().Equal(new EngineCall("Start", "y1"));
        rig.Journal.Select(e => e.Reason).Should().NotContain("stop_unconfirmed");
        rig.Journal.Last().Reason.Should().Be("stop_confirmed");
    }

    [Fact]
    public async Task EngineSwitchStopWait_ReportsFromTheStoppingEngineThatStillPlay_AreIgnored()
    {
        Rig rig = new();
        await rig.OwnerPlays(rig.Spotify, OwnTrack, 195_000);
        await rig.Request(Item("y1", EngineKind.YouTube));
        await SpotifyMovesOn(rig, OwnTrack, OwnNextTrack);
        int journaled = rig.Journal.Count;

        await rig.OwnerPlays(rig.Spotify, OwnNextTrack, 2_000);

        rig.YouTube.Calls.Should().BeEmpty();
        rig.Journal.Should().HaveCount(journaled);
    }

    [Fact]
    public async Task Blocked_OutputAttached_GoesIdleAndStartsTheKeptHeadAgain()
    {
        Rig rig = new();
        PlaybackItem a = Item("a");
        await rig.Request(a);
        rig.Clock.Advance(TimeSpan.FromSeconds(10));
        await rig.Director.CheckDeadlinesAsync();
        rig.Director.State.Kind.Should().Be(PlaybackStateKind.Blocked);

        await rig.Director.HandleAsync(new OutputAttached());

        // Spotify accepted the first start, so it still holds the track in its own queue: no second send.
        rig.Spotify.Calls.Should().Equal(new EngineCall("Start", "a"));
        rig.Director.State.Should().Be(PlaybackState.Starting(EngineKind.Spotify, a));
        rig.Journal.Select(e => (e.From, e.To, e.Reason))
            .Should()
            .Equal(
                ("Idle", "Starting", "start_head"),
                ("Starting", "Blocked", "start_timeout"),
                ("Blocked", "Idle", "output_attached"),
                ("Idle", "Starting", "start_head")
            );
    }

    [Fact]
    public async Task Blocked_RequestAdded_GoesIdleAndStartsTheKeptHeadOnce()
    {
        Rig rig = new();
        PlaybackItem a = Item("a");
        rig.Spotify.StartResult = EngineStartResult.Refused("device gone");
        await rig.Request(a);
        rig.Director.State.Should().Be(PlaybackState.Blocked("device gone"));
        rig.Spotify.StartResult = EngineStartResult.Ok;

        await rig.Director.HandleAsync(new RequestAdded());

        rig.Spotify.Calls.Should()
            .Equal(new EngineCall("Start", "a"), new EngineCall("Start", "a"));
        rig.Director.State.Should().Be(PlaybackState.Starting(EngineKind.Spotify, a));
        rig.Journal.Select(e => (e.From, e.To, e.Reason))
            .Should()
            .Equal(
                ("Idle", "Starting", "start_head"),
                ("Starting", "Blocked", "start_refused"),
                ("Blocked", "Idle", "request_added"),
                ("Idle", "Starting", "start_head")
            );
    }

    [Fact]
    public async Task Starting_SkipPauseAndSeek_AreIgnoredAndJournaled_WithNoEngineCall()
    {
        Rig rig = new();
        PlaybackItem a = Item("a");
        await rig.Request(a);

        await rig.Director.HandleAsync(new OwnerSkip());
        await rig.Director.HandleAsync(new OwnerPause());
        await rig.Director.HandleAsync(new OwnerSeek(10_000));

        rig.Director.State.Should().Be(PlaybackState.Starting(EngineKind.Spotify, a));
        rig.Spotify.Calls.Should().Equal(new EngineCall("Start", "a"));
        rig.Journal.Skip(1)
            .Select(e => (e.Input, e.Reason))
            .Should()
            .Equal(("OwnerSkip", "ignored"), ("OwnerPause", "ignored"), ("OwnerSeek", "ignored"));
    }

    [Fact]
    public async Task Starting_FirstFailedStart_BlocksAndKeepsTheHeadWithNoNotice()
    {
        Rig rig = new();
        rig.Spotify.StartResult = EngineStartResult.Refused("device gone");

        await rig.Request(Item("a"));

        rig.Director.State.Should().Be(PlaybackState.Blocked("device gone"));
        rig.QueueIds.Should().Equal("a");
        rig.Bus.Published.OfType<SongPlaybackFailedEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task Blocked_SecondFailedStartOfTheSameItem_DropsItWithANoticeAndStartsTheNext()
    {
        Rig rig = new();
        PlaybackItem a = Item("a", owner: "alice");
        PlaybackItem b = Item("b", EngineKind.YouTube, owner: "bob");
        rig.Spotify.StartResult = EngineStartResult.Refused("device gone");
        await rig.Request(a);
        rig.Director.State.Should().Be(PlaybackState.Blocked("device gone"));

        await rig.Request(b);

        SongPlaybackFailedEvent notice = rig
            .Bus.Published.OfType<SongPlaybackFailedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        notice.BroadcasterId.Should().Be(Channel);
        notice.TrackUri.Should().Be(a.Uri);
        notice.TrackName.Should().Be(a.Title);
        SongRequestDroppedEvent dropped = rig
            .Bus.Published.OfType<SongRequestDroppedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        dropped.ItemId.Should().Be("a");
        dropped.TrackUri.Should().Be(a.Uri);
        rig.QueueIds.Should().Equal("b");
        rig.Spotify.Calls.Should()
            .Equal(new EngineCall("Start", "a"), new EngineCall("Start", "a"));
        rig.YouTube.Calls.Should().Equal(new EngineCall("Start", "b"));
        rig.Director.State.Should().Be(PlaybackState.Starting(EngineKind.YouTube, b));
        rig.Journal.Select(e => (e.From, e.To, e.Reason))
            .Should()
            .Equal(
                ("Idle", "Starting", "start_head"),
                ("Starting", "Blocked", "start_refused"),
                ("Blocked", "Idle", "request_added"),
                ("Idle", "Starting", "start_head"),
                ("Starting", "Idle", "start_dropped"),
                ("Idle", "Starting", "next_item")
            );
    }

    [Fact]
    public async Task Blocked_DroppedItemWithNothingBehindIt_LeavesAnEmptyQueueAndIdle()
    {
        Rig rig = new();
        rig.Spotify.StartResult = EngineStartResult.Refused("device gone");
        await rig.Request(Item("a"));

        await rig.Director.HandleAsync(new OutputAttached());

        rig.QueueIds.Should().BeEmpty();
        rig.Director.State.Should().Be(PlaybackState.Idle);
        rig.Bus.Published.OfType<SongPlaybackFailedEvent>().Should().ContainSingle();
    }

    [Fact]
    public async Task Starting_FailureCountsArePerItem_AFailedOtherItemDoesNotDropThisOne()
    {
        Rig rig = new();
        PlaybackItem a = Item("a", owner: "alice");
        PlaybackItem b = Item("b", owner: "bob");
        rig.Spotify.StartResult = EngineStartResult.Refused("device gone");
        await rig.Request(a);

        rig.Queue.Remove("a");
        await rig.Director.HandleAsync(new OutputAttached());
        await rig.Request(b);

        rig.Bus.Published.OfType<SongPlaybackFailedEvent>().Should().BeEmpty();
        rig.QueueIds.Should().Equal("b");
        rig.Director.State.Should().Be(PlaybackState.Blocked("device gone"));
    }

    [Fact]
    public async Task Starting_WhenTheEngineThrows_BlocksWithATypedReasonAndReleasesTheGate()
    {
        Rig rig = new();
        rig.Spotify.StartThrows = () => new InvalidOperationException("boom");

        Func<Task> request = () => rig.Request(Item("a"));

        await request.Should().NotThrowAsync();
        rig.Director.State.Kind.Should().Be(PlaybackStateKind.Blocked);
        rig.Director.State.Reason.Should().Be("start failed: InvalidOperationException");
        rig.QueueIds.Should().Equal("a");
        rig.Journal.Last().Reason.Should().Be("start_refused");

        rig.Spotify.StartThrows = null;
        await rig.Director.HandleAsync(new OutputAttached());
        rig.Director.State.Kind.Should().Be(PlaybackStateKind.Starting);
    }

    [Fact]
    public async Task Starting_WhenTheEngineThrowsTwice_DropsTheItemWithANotice()
    {
        Rig rig = new();
        rig.Spotify.StartThrows = () => new InvalidOperationException("boom");
        await rig.Request(Item("a"));

        await rig.Director.HandleAsync(new OutputAttached());

        rig.QueueIds.Should().BeEmpty();
        rig.Director.State.Should().Be(PlaybackState.Idle);
        rig.Bus.Published.OfType<SongPlaybackFailedEvent>().Should().ContainSingle();
    }

    [Fact]
    public async Task Starting_WhenTheCallerCancels_TheCancellationPropagatesAndNothingIsBlocked()
    {
        Rig rig = new();
        using CancellationTokenSource cts = new();
        rig.Spotify.StartThrows = () =>
        {
            cts.Cancel();
            return new OperationCanceledException(cts.Token);
        };
        rig.Queue.Enqueue(Item("a"));

        Func<Task> request = () => rig.Director.HandleAsync(new RequestAdded(), cts.Token);

        await request.Should().ThrowAsync<OperationCanceledException>();
        rig.Director.State.Kind.Should().NotBe(PlaybackStateKind.Blocked);
        rig.QueueIds.Should().Equal("a");
    }
}
