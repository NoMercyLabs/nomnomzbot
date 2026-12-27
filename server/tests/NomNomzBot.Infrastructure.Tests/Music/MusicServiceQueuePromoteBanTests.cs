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

using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Integrations;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Music.Playback;
using NomNomzBot.Infrastructure.Notifications;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Music;

/// <summary>
/// S067a — proves <see cref="MusicService.PromoteToTopAsync"/> actually reorders the live fair queue
/// (not just returns true) and <see cref="MusicService.BanQueuedTrackAsync"/> actually calls
/// <see cref="IBlockedTrackService.BlockAsync"/> with the target queued track (not "now playing") and
/// removes it from the queue.
/// </summary>
public sealed class MusicServiceQueuePromoteBanTests
{
    private static readonly Guid ChannelId = Guid.Parse("0192a000-0000-7000-8000-0000000f0003");

    [Fact]
    public async Task PromoteToTop_moves_the_targeted_entry_to_the_front_of_the_real_queue()
    {
        SongRequestQueueStore store = new();
        (MusicService sut, RecordingEventBus bus, MusicTestDbContext _) = Build(store);
        await sut.AddToQueueAsync(ChannelId.ToString(), "spotify:track:q1", "viewer1");
        await sut.AddToQueueAsync(ChannelId.ToString(), "spotify:track:q2", "viewer2");
        store.SetInFlight(ChannelId.ToString(), null);

        bool moved = await sut.PromoteToTopAsync(ChannelId.ToString(), 1);

        moved.Should().BeTrue();
        MusicQueue queue = await sut.GetQueueAsync(ChannelId.ToString());
        queue.Queue.Should().HaveCount(2);
        queue.Queue[0].RequestedBy.Should().Be("viewer2");
        queue.Queue[1].RequestedBy.Should().Be("viewer1");

        SongRequestQueueChangedEvent last = bus
            .Published.OfType<SongRequestQueueChangedEvent>()
            .Last();
        last.Items.Should().HaveCount(2);
        last.Items[0].RequestedBy.Should().Be("viewer2");
    }

    /// <summary>Live 2026-10-15: a bump landed ahead of the song already handed to Spotify, so when that
    /// song started, "drop everything through the playing track" deleted the bumped songs too.</summary>
    [Fact]
    public async Task PromoteToTop_never_jumps_the_in_flight_song_and_the_bump_survives_its_start()
    {
        SongRequestQueueStore store = new();
        (MusicService sut, RecordingEventBus bus, MusicTestDbContext _) = Build(store);
        string channel = ChannelId.ToString();
        await sut.AddToQueueAsync(channel, "spotify:track:q1", "viewer1");
        await sut.AddToQueueAsync(channel, "spotify:track:q2", "viewer2");
        FairQueue<SongRequestEntry> queue = store.TryGet(channel)!;
        store.SetInFlight(channel, queue.Peek());

        await sut.PromoteToTopAsync(channel, 1);

        (await QueueOrder(sut)).Should().Equal("viewer1", "viewer2");

        PlaybackDirectorTestKit.FakeEngineFactory engines = new();
        SongRequestQueueReconciler reconciler = new(
            store,
            new NoOpSongRequestQueuePersistence(),
            bus,
            new PlaybackDirectorRegistry(
                store,
                engines,
                bus,
                TimeProvider.System,
                new OutboundSanctionAccessor()
            )
        );
        SongRequestEntry bumped = queue
            .GetSnapshot()
            .Single(e => e.Item.RequestedBy == "viewer2")
            .Item;
        await reconciler.HandleAsync(PlaybackReport(isPlaying: true, trackEnded: false));

        (await QueueOrder(sut)).Should().Equal("viewer2");
        store.GetInFlight(channel).Should().BeNull("the started song freed the provider");
        string bumpedId =
            bumped.Code.Length > 0 ? bumped.Code : $"{bumped.TrackUri}|{bumped.RequestedBy}";
        List<PlaybackDirectorTestKit.EngineCall> lineUpOnly = [new("QueueNext", bumpedId)];
        engines
            .EngineOf(ChannelId, EngineKind.Spotify)
            .Calls.Should()
            .Equal(
                lineUpOnly,
                "the bumped song is lined up in Spotify's own queue, never started over the playing one"
            );

        await reconciler.HandleAsync(PlaybackReport(isPlaying: true, trackEnded: true));

        // Spotify plays the lined-up song by itself: no start, and no second line-up.
        (await QueueOrder(sut))
            .Should()
            .Equal("viewer2");
        engines.EngineOf(ChannelId, EngineKind.Spotify).Calls.Should().Equal(lineUpOnly);
    }

    private static PlaybackStateChangedEvent PlaybackReport(bool isPlaying, bool trackEnded) =>
        new()
        {
            BroadcasterId = ChannelId,
            IsPlaying = isPlaying,
            TrackEnded = trackEnded,
            TrackUri = "spotify:track:q1",
            TrackName = "Song Q1",
            Provider = "spotify",
            ObservedAt = DateTimeOffset.UtcNow,
        };

    [Fact]
    public async Task Move_onto_the_in_flight_song_lands_just_behind_it_and_the_in_flight_song_cannot_move()
    {
        SongRequestQueueStore store = new();
        (MusicService sut, RecordingEventBus _, MusicTestDbContext _) = Build(store);
        string channel = ChannelId.ToString();
        await sut.AddToQueueAsync(channel, "spotify:track:q1", "viewer1");
        await sut.AddToQueueAsync(channel, "spotify:track:q2", "viewer2");
        await sut.AddToQueueAsync(channel, "spotify:track:q3", "viewer3");
        store.SetInFlight(channel, store.TryGet(channel)!.Peek());

        Result moved = await sut.MoveAsync(channel, 2, 0);
        Result movedInFlight = await sut.MoveAsync(channel, 0, 2);

        moved.IsSuccess.Should().BeTrue();
        movedInFlight.IsFailure.Should().BeTrue();
        (await QueueOrder(sut)).Should().Equal("viewer1", "viewer3", "viewer2");
    }

    [Fact]
    public async Task PromoteToTop_out_of_range_position_returns_false_and_leaves_the_queue_untouched()
    {
        (MusicService sut, RecordingEventBus bus, MusicTestDbContext _) = Build();
        await sut.AddToQueueAsync(ChannelId.ToString(), "spotify:track:q1", "viewer1");

        bool moved = await sut.PromoteToTopAsync(ChannelId.ToString(), 5);

        moved.Should().BeFalse();
        MusicQueue queue = await sut.GetQueueAsync(ChannelId.ToString());
        queue.Queue.Should().ContainSingle(i => i.RequestedBy == "viewer1");
        // Only the enqueue publish fired — no spurious change event for a no-op.
        bus.Published.OfType<SongRequestQueueChangedEvent>().Should().HaveCount(1);
    }

    [Fact]
    public async Task BanQueuedTrack_blocks_the_targeted_track_not_whatever_is_playing()
    {
        (MusicService sut, RecordingEventBus bus, MusicTestDbContext db) = Build();
        await sut.AddToQueueAsync(ChannelId.ToString(), "spotify:track:q1", "viewer1");
        await sut.AddToQueueAsync(ChannelId.ToString(), "spotify:track:q2", "viewer2");

        Result<BlockedTrackDto> result = await sut.BanQueuedTrackAsync(
            ChannelId.ToString(),
            1, // "Song Q2" at position 1 — never played, distinct from any "now playing" track
            "moderator-1"
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.TrackUri.Should().Be("spotify:track:q2");
        result.Value.BlockedByUserId.Should().Be("moderator-1");

        db.BlockedTracks.Should().ContainSingle(t => t.TrackUri == "spotify:track:q2");

        // Banned entries are pulled from the live queue too.
        MusicQueue queue = await sut.GetQueueAsync(ChannelId.ToString());
        queue.Queue.Should().ContainSingle(i => i.RequestedBy == "viewer1");

        SongRequestQueueChangedEvent last = bus
            .Published.OfType<SongRequestQueueChangedEvent>()
            .Last();
        last.Items.Should().ContainSingle(i => i.RequestedBy == "viewer1");
    }

    [Fact]
    public async Task Banning_a_held_youtube_request_files_it_under_youtube_and_skips_it_when_it_starts()
    {
        SongRequestQueueStore store = new();
        (MusicService sut, _, MusicTestDbContext db) = Build(store);
        string channel = ChannelId.ToString();
        await sut.AddToQueueAsync(channel, "spotify:track:q1", "viewer1");
        const string video = "https://www.youtube.com/watch?v=dQw4w9WgXcQ";
        FairQueue<SongRequestEntry> queue = store.TryGet(channel)!;
        SongRequestEntry held = new(
            video,
            "Video",
            "Artist",
            null,
            200_000,
            "viewer2",
            0,
            null,
            string.Empty,
            Provider: "youtube"
        );
        queue.Enqueue("viewer2", held);
        store.SetInFlight(channel, held);

        Result<BlockedTrackDto> result = await sut.BanQueuedTrackAsync(channel, 1);

        result.IsSuccess.Should().BeTrue();
        db.BlockedTracks.Should().ContainSingle(t => t.Provider == "youtube");
        store.GetInFlight(channel).Should().BeNull();
        store.TryConsumeRetraction(channel, video).Should().BeTrue();
    }

    [Fact]
    public async Task BanQueuedTrack_out_of_range_position_fails_without_touching_the_blocklist()
    {
        (MusicService sut, _, MusicTestDbContext db) = Build();
        await sut.AddToQueueAsync(ChannelId.ToString(), "spotify:track:q1", "viewer1");

        Result<BlockedTrackDto> result = await sut.BanQueuedTrackAsync(ChannelId.ToString(), 3);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
        db.BlockedTracks.Should().BeEmpty();
    }

    private static async Task<(MusicService Sut, RecordingEventBus Bus)> BuildWithThreeQueued()
    {
        SongRequestQueueStore store = new();
        (MusicService sut, RecordingEventBus bus, MusicTestDbContext _) = Build(store);
        await sut.AddToQueueAsync(ChannelId.ToString(), "spotify:track:q1", "viewer1");
        await sut.AddToQueueAsync(ChannelId.ToString(), "spotify:track:q2", "viewer2");
        await sut.AddToQueueAsync(ChannelId.ToString(), "spotify:track:q3", "viewer3");
        // The first add hands q1 to the player; these cases cover a queue nothing was handed from yet.
        store.SetInFlight(ChannelId.ToString(), null);
        return (sut, bus);
    }

    private static async Task<List<string?>> QueueOrder(MusicService sut)
    {
        MusicQueue queue = await sut.GetQueueAsync(ChannelId.ToString());
        return [.. queue.Queue.Select(i => i.RequestedBy)];
    }

    [Fact]
    public async Task Move_down_to_the_end_places_the_item_last_and_publishes_the_new_order()
    {
        (MusicService sut, RecordingEventBus bus) = await BuildWithThreeQueued();

        Result result = await sut.MoveAsync(ChannelId.ToString(), 0, 2);

        result.IsSuccess.Should().BeTrue();
        (await QueueOrder(sut)).Should().Equal("viewer2", "viewer3", "viewer1");
        SongRequestQueueChangedEvent last = bus
            .Published.OfType<SongRequestQueueChangedEvent>()
            .Last();
        last.Items.Select(i => i.RequestedBy).Should().Equal("viewer2", "viewer3", "viewer1");
    }

    [Fact]
    public async Task Move_up_places_the_item_exactly_at_the_dropped_position()
    {
        (MusicService sut, RecordingEventBus bus) = await BuildWithThreeQueued();

        Result result = await sut.MoveAsync(ChannelId.ToString(), 2, 1);

        result.IsSuccess.Should().BeTrue();
        (await QueueOrder(sut)).Should().Equal("viewer1", "viewer3", "viewer2");
        bus.Published.OfType<SongRequestQueueChangedEvent>()
            .Last()
            .Items.Select(i => i.RequestedBy)
            .Should()
            .Equal("viewer1", "viewer3", "viewer2");
    }

    [Fact]
    public async Task Move_to_the_same_position_succeeds_without_changing_anything()
    {
        (MusicService sut, RecordingEventBus bus) = await BuildWithThreeQueued();
        int publishedBefore = bus.Published.OfType<SongRequestQueueChangedEvent>().Count();

        Result result = await sut.MoveAsync(ChannelId.ToString(), 1, 1);

        result.IsSuccess.Should().BeTrue();
        (await QueueOrder(sut)).Should().Equal("viewer1", "viewer2", "viewer3");
        bus.Published.OfType<SongRequestQueueChangedEvent>().Should().HaveCount(publishedBefore);
    }

    [Fact]
    public async Task Move_from_out_of_range_is_not_found_and_leaves_the_queue_untouched()
    {
        (MusicService sut, RecordingEventBus bus) = await BuildWithThreeQueued();
        int publishedBefore = bus.Published.OfType<SongRequestQueueChangedEvent>().Count();

        Result result = await sut.MoveAsync(ChannelId.ToString(), 3, 0);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
        (await QueueOrder(sut)).Should().Equal("viewer1", "viewer2", "viewer3");
        bus.Published.OfType<SongRequestQueueChangedEvent>().Should().HaveCount(publishedBefore);
    }

    [Fact]
    public async Task Move_to_out_of_range_fails_validation_and_leaves_the_queue_untouched()
    {
        (MusicService sut, RecordingEventBus bus) = await BuildWithThreeQueued();
        int publishedBefore = bus.Published.OfType<SongRequestQueueChangedEvent>().Count();

        Result result = await sut.MoveAsync(ChannelId.ToString(), 0, 3);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        (await QueueOrder(sut)).Should().Equal("viewer1", "viewer2", "viewer3");
        bus.Published.OfType<SongRequestQueueChangedEvent>().Should().HaveCount(publishedBefore);
    }

    [Fact]
    public async Task Move_keeps_fair_ranking_for_a_later_request_from_the_moved_owner()
    {
        (MusicService sut, _) = await BuildWithThreeQueued();
        await sut.MoveAsync(ChannelId.ToString(), 0, 2);

        // viewer1's item now sits last with rank 1; their next request is rank 2 and lands after it.
        await sut.AddToQueueAsync(ChannelId.ToString(), "spotify:track:q4", "viewer1");

        (await QueueOrder(sut)).Should().Equal("viewer2", "viewer3", "viewer1", "viewer1");
    }

    private static (MusicService Sut, RecordingEventBus Bus, MusicTestDbContext Db) Build(
        SongRequestQueueStore? store = null
    )
    {
        MusicTestDbContext db = MusicTestDbContext.New();
        db.Services.Add(
            new()
            {
                Id = Guid.NewGuid().ToString(),
                Name = "spotify",
                BroadcasterId = ChannelId,
                Enabled = true,
                AccessToken = "test-access-token",
            }
        );
        db.SaveChanges();

        FakeIntegrationTokenVault vault = new(db);
        vault.SeedConnectedSpotify(ChannelId);

        SpotifyMusicProvider spotify = new(
            db,
            vault,
            new InMemoryIntegrationCapabilityStore(),
            new LastActiveSpotifyDeviceTracker(),
            new SpotifyRateLimitCooldowns(new NullActionRequiredChangeNotifier()),
            new SingleHandlerClientFactory(new QueueFakeSpotifyHandler()),
            TimeProvider.System,
            NullLogger<SpotifyMusicProvider>.Instance,
            NullSystemCredentialsProvider.Instance,
            new ConnectionRefreshGate(),
            new NullChannelCredentialsResolver(NullSystemCredentialsProvider.Instance),
            new OutboundSanctionAccessor()
        );

        RecordingEventBus bus = new();
        ISongRequestQueueStore directorStore = store ?? new SongRequestQueueStore();
        MusicService sut = new(
            [spotify],
            db,
            bus,
            new BlockedTrackService(db),
            directorStore,
            new NoOpSongRequestQueuePersistence(),
            NullLogger<MusicService>.Instance,
            new InMemoryIntegrationCapabilityStore(),
            PermissiveMusicConfigService.Instance,
            Substitute.For<ICurrencyAccountService>(),
            new NowPlayingCache(),
            new OutboundSanctionAccessor(),
            Substitute.For<IUserIdentityService>(),
            Substitute.For<IForeignLinkTitleLookup>(),
            DirectorRig.Of(directorStore).Registry,
            DirectorRig.Of(directorStore).Registry
        );
        return (sut, bus, db);
    }

    /// <summary>Stubs the Spotify surface these flows touch: search resolves either of two distinct
    /// tracks by URI, currently-playing returns "nothing playing" (204), every mutation returns 204.</summary>
    private sealed class QueueFakeSpotifyHandler : HttpMessageHandler
    {
        private const string SearchJsonQ1 = """
            {"tracks":{"items":[{"name":"Song Q1","uri":"spotify:track:q1","duration_ms":200000,"artists":[{"name":"Artist"}],"album":{"name":"Album","images":[]}}]}}
            """;
        private const string SearchJsonQ2 = """
            {"tracks":{"items":[{"name":"Song Q2","uri":"spotify:track:q2","duration_ms":210000,"artists":[{"name":"Artist"}],"album":{"name":"Album","images":[]}}]}}
            """;

        private const string SearchJsonQ3 = """
            {"tracks":{"items":[{"name":"Song Q3","uri":"spotify:track:q3","duration_ms":220000,"artists":[{"name":"Artist"}],"album":{"name":"Album","images":[]}}]}}
            """;
        private const string SearchJsonQ4 = """
            {"tracks":{"items":[{"name":"Song Q4","uri":"spotify:track:q4","duration_ms":230000,"artists":[{"name":"Artist"}],"album":{"name":"Album","images":[]}}]}}
            """;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            bool isSearch = request.RequestUri!.AbsolutePath.EndsWith(
                "/search",
                StringComparison.Ordinal
            );

            if (!isSearch)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));

            string query = request.RequestUri!.Query;
            string json =
                query.Contains("q1", StringComparison.OrdinalIgnoreCase) ? SearchJsonQ1
                : query.Contains("q3", StringComparison.OrdinalIgnoreCase) ? SearchJsonQ3
                : query.Contains("q4", StringComparison.OrdinalIgnoreCase) ? SearchJsonQ4
                : SearchJsonQ2;

            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json"),
                }
            );
        }
    }
}
