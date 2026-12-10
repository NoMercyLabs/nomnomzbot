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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Integrations;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Notifications;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Music;

/// <summary>
/// Proves E4's mutation-path leg: <see cref="MusicService"/>'s play/pause/skip/play-context actions publish a
/// <see cref="PlaybackStateChangedEvent"/> the instant they succeed — carrying the FRESHLY re-read track/play
/// state, not a guess — so the dashboard/overlay update instantly instead of waiting for the next
/// <c>MusicStatePollingService</c> tick. Exercises the real <see cref="SpotifyMusicProvider"/> resolution path
/// (<c>MusicService.GetActiveProviderAsync</c> matches by concrete provider type), stubbing only the HTTP
/// transport, so the test proves the actual production wiring, not a substitute.
/// </summary>
public sealed class MusicServicePlaybackPublishTests
{
    private static readonly Guid ChannelId = Guid.Parse("0192a000-0000-7000-8000-0000000f0001");

    [Fact]
    public async Task PlayAsync_publishes_the_freshly_read_state_on_success()
    {
        (MusicService sut, RecordingEventBus bus, _, DirectorRig rig) = await BuildOwnerMusicAsync(
            TrackJson("Song A", isPlaying: true),
            paused: true
        );

        Result ok = await sut.PlayAsync(ChannelId.ToString());

        ok.IsSuccess.Should().BeTrue();
        rig.Registry.StateOf(ChannelId)
            .Should()
            .Be(PlaybackState.Playing(EngineKind.Spotify, null));
        rig.Engines.EngineOf(ChannelId, EngineKind.Spotify)
            .Calls.Select(c => c.Name)
            .Should()
            .Equal("Pause", "Resume");
        PlaybackStateChangedEvent published = bus
            .Published.OfType<PlaybackStateChangedEvent>()
            .Single();
        published.BroadcasterId.Should().Be(ChannelId);
        published.IsPlaying.Should().BeTrue();
        published.TrackName.Should().Be("Song A");
        published.Artist.Should().Be("Artist");
        published.Album.Should().Be("Album");
        published.DurationMs.Should().Be(200000);
        published.ProgressMs.Should().Be(1000);
        published.Provider.Should().Be("spotify");
        published.ObservedAt.Should().NotBe(default);
        // Nothing in our fair queue claims this track — the streamer started it themselves, so the
        // overlay must get NO requester, never an empty string (S-MUSIC-5b).
        published.RequestedBy.Should().BeNull();
    }

    /// <summary>
    /// S-MUSIC-5b: the owner's ask was "the current playing song should say who redeemed it if it was
    /// redeemed by !sr" — <c>SongCurrentAction</c> already names the requester in the !song chat reply via
    /// <c>MusicService.RequesterOfPlayingTrack</c>; this proves the SAME fact reaches the standing
    /// now-playing overlay's own event, not just the pull-based chat command.
    /// </summary>
    [Fact]
    public async Task PlayAsync_publishes_the_requester_when_the_playing_track_was_requested()
    {
        SongRequestQueueStore queueStore = new();
        queueStore.SetInFlight(
            ChannelId.ToString(),
            new("spotify:track:x", "Song A", "Artist", null, 200000, "viewer1", 0, null, "")
        );
        (MusicService sut, RecordingEventBus bus, _, _) = await BuildOwnerMusicAsync(
            TrackJson("Song A", isPlaying: true),
            paused: true,
            queueStore: queueStore
        );

        Result ok = await sut.PlayAsync(ChannelId.ToString());

        ok.IsSuccess.Should().BeTrue();
        bus.Published.OfType<PlaybackStateChangedEvent>()
            .Single()
            .RequestedBy.Should()
            .Be("viewer1");
    }

    /// <summary>The negative half: a queue entry exists but for a DIFFERENT track (the fair queue's
    /// in-flight has already moved on, or nothing matches) — the overlay must get no requester, not the
    /// stale one.</summary>
    [Fact]
    public async Task PlayAsync_publishes_no_requester_when_the_in_flight_entry_is_a_different_track()
    {
        SongRequestQueueStore queueStore = new();
        queueStore.SetInFlight(
            ChannelId.ToString(),
            new(
                "spotify:track:some-other-track",
                "Some Other Track",
                "Artist",
                null,
                200000,
                "viewer1",
                0,
                null,
                ""
            )
        );
        (MusicService sut, RecordingEventBus bus, _, _) = await BuildOwnerMusicAsync(
            TrackJson("Song A", isPlaying: true),
            paused: true,
            queueStore: queueStore
        );

        Result ok = await sut.PlayAsync(ChannelId.ToString());

        ok.IsSuccess.Should().BeTrue();
        bus.Published.OfType<PlaybackStateChangedEvent>().Single().RequestedBy.Should().BeNull();
    }

    /// <summary>The fair queue learns whose song plays: that viewer's next request ranks second, behind
    /// other viewers' first requests, so nobody gets a back-to-back play.</summary>
    [Fact]
    public async Task PlayAsync_makes_the_requester_of_the_playing_song_rank_second_in_the_fair_queue()
    {
        SongRequestQueueStore queueStore = new();
        queueStore.SetInFlight(
            ChannelId.ToString(),
            new("spotify:track:x", "Song A", "Artist", null, 200000, "viewer1", 0, null, "")
        );
        FairQueue<SongRequestEntry> queue = queueStore.GetOrCreate(ChannelId.ToString());
        (MusicService sut, _, _, _) = await BuildOwnerMusicAsync(
            TrackJson("Song A", isPlaying: true),
            paused: true,
            queueStore: queueStore
        );

        (await sut.PlayAsync(ChannelId.ToString())).IsSuccess.Should().BeTrue();
        queue.Enqueue(
            "viewer1",
            new("spotify:track:next", "Song B", "Artist", null, 1000, "viewer1", 0, null, "")
        );

        queue.GetSnapshot().Single().Rank.Should().Be(2);
    }

    /// <summary>A playing song nobody requested clears the extra rank again.</summary>
    [Fact]
    public async Task PlayAsync_gives_no_extra_rank_when_the_playing_song_was_not_requested()
    {
        SongRequestQueueStore queueStore = new();
        FairQueue<SongRequestEntry> queue = queueStore.GetOrCreate(ChannelId.ToString());
        queue.SetNowPlayingOwner("viewer1");
        (MusicService sut, _, _, _) = await BuildOwnerMusicAsync(
            TrackJson("Song A", isPlaying: true),
            paused: true,
            queueStore: queueStore
        );

        (await sut.PlayAsync(ChannelId.ToString())).IsSuccess.Should().BeTrue();
        queue.Enqueue(
            "viewer1",
            new("spotify:track:next", "Song B", "Artist", null, 1000, "viewer1", 0, null, "")
        );

        queue.GetSnapshot().Single().Rank.Should().Be(1);
    }

    [Fact]
    public async Task PauseAsync_publishes_state_reflecting_paused()
    {
        (MusicService sut, RecordingEventBus bus, _, DirectorRig rig) = await BuildOwnerMusicAsync(
            TrackJson("Song A", isPlaying: false),
            paused: false
        );

        Result ok = await sut.PauseAsync(ChannelId.ToString());

        ok.IsSuccess.Should().BeTrue();
        rig.Registry.StateOf(ChannelId)
            .Should()
            .Be(PlaybackState.PausedByOwner(EngineKind.Spotify, null));
        rig.Engines.EngineOf(ChannelId, EngineKind.Spotify)
            .Calls.Select(c => c.Name)
            .Should()
            .Equal("Pause");
        PlaybackStateChangedEvent published = bus
            .Published.OfType<PlaybackStateChangedEvent>()
            .Single();
        published.IsPlaying.Should().BeFalse();
        published.TrackName.Should().Be("Song A");
    }

    /// <summary>
    /// The actual latency fix: pausing/resuming has a KNOWN outcome (the track doesn't change, only
    /// IsPlaying does), so with a fresh <see cref="INowPlayingCache"/> entry — the ordinary case for an
    /// actively streaming channel, kept warm every 1s by <c>MusicStatePollingService</c> — PauseAsync must
    /// publish off that cached snapshot instead of issuing a second live GET /me/player. That second call
    /// used to sit in series with the pause command itself on every Stream Deck press, roughly doubling
    /// the time before anything downstream (dashboard, overlay, Stream Deck) saw the new state — and it
    /// could race Spotify's own playback-state propagation delay (a GET right after a PUT can still echo
    /// the pre-mutation state).
    /// </summary>
    [Fact]
    public async Task PauseAsync_skips_the_second_provider_round_trip_when_the_cache_is_warm()
    {
        INowPlayingCache cache = new NowPlayingCache();
        (MusicService sut, RecordingEventBus bus, FakeSpotifyHttpHandler handler, _) =
            await BuildOwnerMusicAsync(
                TrackJson("Song A", isPlaying: true),
                paused: false,
                cache: cache
            );

        // Warms the cache exactly the way the poller does: one real read.
        await sut.GetNowPlayingAsync(ChannelId.ToString());
        handler.NowPlayingReadCount.Should().Be(1);

        Result ok = await sut.PauseAsync(ChannelId.ToString());

        ok.IsSuccess.Should().BeTrue();
        handler
            .NowPlayingReadCount.Should()
            .Be(1, "pause must publish from the warm cache, not a second live GET");
        PlaybackStateChangedEvent published = bus
            .Published.OfType<PlaybackStateChangedEvent>()
            .Last();
        published.IsPlaying.Should().BeFalse();
        published
            .TrackName.Should()
            .Be("Song A", "the track itself is carried over from the cache");
        published.Artist.Should().Be("Artist");
        published.DurationMs.Should().Be(200000);
    }

    /// <summary>The other half: without ANY prior real read (nothing cached yet — e.g. right after the
    /// backend starts, before the poller's first tick), Pause must still fall back to a real fetch rather
    /// than publishing a guess or failing.</summary>
    [Fact]
    public async Task PauseAsync_falls_back_to_a_real_fetch_when_nothing_is_cached_yet()
    {
        (MusicService sut, RecordingEventBus bus, FakeSpotifyHttpHandler handler, _) =
            await BuildOwnerMusicAsync(TrackJson("Song A", isPlaying: false), paused: false);

        Result ok = await sut.PauseAsync(ChannelId.ToString());

        ok.IsSuccess.Should().BeTrue();
        handler.NowPlayingReadCount.Should().Be(1, "no cache existed, so a real read was required");
        bus.Published.OfType<PlaybackStateChangedEvent>().Single().IsPlaying.Should().BeFalse();
    }

    /// <summary>A stale cache entry (older than the freshness window) must NOT be trusted — Pause should
    /// re-fetch rather than publish state that could be meaningfully out of date.</summary>
    [Fact]
    public async Task PauseAsync_ignores_a_stale_cache_entry_and_refetches()
    {
        INowPlayingCache cache = new NowPlayingCache();
        (MusicService sut, RecordingEventBus bus, FakeSpotifyHttpHandler handler, _) =
            await BuildOwnerMusicAsync(
                TrackJson("Song A", isPlaying: true),
                paused: false,
                cache: cache
            );
        await sut.GetNowPlayingAsync(ChannelId.ToString());
        handler.NowPlayingReadCount.Should().Be(1);

        // Directly age the entry past the freshness window rather than sleeping the test — proves the
        // staleness check itself, not a timing coincidence.
        cache.Set(
            ChannelId,
            new TrackInfo
            {
                TrackName = "Song A",
                Artist = "Artist",
                Album = "Album",
                TrackUri = "spotify:track:x",
                Provider = "spotify",
                IsPlaying = true,
            },
            DateTimeOffset.UtcNow.AddSeconds(-30)
        );

        Result ok = await sut.PauseAsync(ChannelId.ToString());

        ok.IsSuccess.Should().BeTrue();
        handler
            .NowPlayingReadCount.Should()
            .Be(
                2,
                "the cache entry was stale, so pause must have refetched rather than trusting it"
            );
        // The fallback path ignores `assumeIsPlaying` entirely and believes whatever the real fetch
        // reports (the fixture's canned isPlaying: true) — proving a stale cache doesn't just get a
        // slower version of the SAME trust-the-caller shortcut, it genuinely defers to the provider.
        bus.Published.OfType<PlaybackStateChangedEvent>().Last().IsPlaying.Should().BeTrue();
    }

    [Fact]
    public async Task SkipAsync_publishes_the_next_tracks_state()
    {
        (MusicService sut, RecordingEventBus bus, _) = await BuildPlayingAsync(
            TrackJson("Song B", isPlaying: true)
        );

        Result ok = await sut.SkipAsync(ChannelId.ToString(), "4242");

        ok.IsSuccess.Should().BeTrue();
        PlaybackStateChangedEvent published = bus
            .Published.OfType<PlaybackStateChangedEvent>()
            .Single();
        published.TrackName.Should().Be("Song B");
        published.IsPlaying.Should().BeTrue();
    }

    [Fact]
    public async Task SkipAsync_raises_SongSkipped_with_the_internal_id_of_a_chat_actor_and_the_track()
    {
        Guid viewerId = Guid.NewGuid();
        (MusicService sut, RecordingEventBus bus, _) = await BuildPlayingAsync(
            TrackJson("Song B", isPlaying: true),
            db => SeedViewer(db, viewerId, "4242", AuthEnums.Platform.Twitch)
        );

        Result ok = await sut.SkipAsync(ChannelId.ToString(), "4242", AuthEnums.Platform.Twitch);

        ok.IsSuccess.Should().BeTrue();
        SongSkippedEvent skipped = bus.Published.OfType<SongSkippedEvent>().Single();
        skipped.BroadcasterId.Should().Be(ChannelId);
        skipped.SkippedByUserId.Should().Be(viewerId.ToString());
        skipped.TrackName.Should().Be("Song B");
    }

    [Fact]
    public async Task SkipAsync_resolves_a_kick_chatter_through_their_kick_identity()
    {
        Guid kickViewer = Guid.NewGuid();
        (MusicService sut, RecordingEventBus bus, _) = await BuildPlayingAsync(
            TrackJson("Song B", isPlaying: true),
            db => SeedViewer(db, kickViewer, "kick-777", AuthEnums.Platform.Kick)
        );

        Result ok = await sut.SkipAsync(ChannelId.ToString(), "kick-777", AuthEnums.Platform.Kick);

        ok.IsSuccess.Should().BeTrue();
        bus.Published.OfType<SongSkippedEvent>()
            .Single()
            .SkippedByUserId.Should()
            .Be(kickViewer.ToString());
    }

    [Fact]
    public async Task SkipAsync_without_a_platform_still_resolves_a_twitch_chatter()
    {
        Guid twitchViewer = Guid.NewGuid();
        (MusicService sut, RecordingEventBus bus, _) = await BuildPlayingAsync(
            TrackJson("Song B", isPlaying: true),
            db => SeedViewer(db, twitchViewer, "4242", AuthEnums.Platform.Twitch)
        );

        await sut.SkipAsync(ChannelId.ToString(), "4242");

        bus.Published.OfType<SongSkippedEvent>()
            .Single()
            .SkippedByUserId.Should()
            .Be(twitchViewer.ToString());
    }

    [Fact]
    public async Task SkipAsync_never_maps_an_unknown_kick_id_onto_a_twitch_user_with_the_same_number()
    {
        (MusicService sut, RecordingEventBus bus, _) = await BuildPlayingAsync(
            TrackJson("Song B", isPlaying: true),
            db => SeedViewer(db, Guid.NewGuid(), "5555", AuthEnums.Platform.Twitch)
        );

        await sut.SkipAsync(ChannelId.ToString(), "5555", AuthEnums.Platform.Kick);

        bus.Published.OfType<SongSkippedEvent>().Single().SkippedByUserId.Should().BeEmpty();
    }

    [Fact]
    public async Task SkipAsync_resolves_a_twitch_chatter_who_has_no_identity_row_yet()
    {
        Guid preIdentityUser = Guid.NewGuid();
        (MusicService sut, RecordingEventBus bus, _) = await BuildPlayingAsync(
            TrackJson("Song B", isPlaying: true),
            db =>
                db.Users.Add(
                    new User
                    {
                        Id = preIdentityUser,
                        TwitchUserId = "4242",
                        Username = "viewer",
                        UsernameNormalized = "viewer",
                        DisplayName = "Viewer",
                    }
                )
        );

        await sut.SkipAsync(ChannelId.ToString(), "4242", AuthEnums.Platform.Twitch);

        bus.Published.OfType<SongSkippedEvent>()
            .Single()
            .SkippedByUserId.Should()
            .Be(preIdentityUser.ToString());
    }

    private static void SeedViewer(
        MusicTestDbContext db,
        Guid userId,
        string providerUserId,
        string provider
    )
    {
        db.Users.Add(
            new User
            {
                Id = userId,
                TwitchUserId = provider == AuthEnums.Platform.Twitch ? providerUserId : null,
                Username = "viewer",
                UsernameNormalized = "viewer",
                DisplayName = "Viewer",
            }
        );
        db.UserIdentities.Add(
            new UserIdentity
            {
                UserId = userId,
                Provider = provider,
                ProviderUserId = providerUserId,
                ProviderUsername = "viewer",
            }
        );
    }

    [Fact]
    public async Task SkipAsync_keeps_the_internal_id_a_dashboard_actor_already_holds()
    {
        Guid dashboardUser = Guid.NewGuid();
        (MusicService sut, RecordingEventBus bus, _) = await BuildPlayingAsync(
            TrackJson("Song B", isPlaying: true)
        );

        await sut.SkipAsync(ChannelId.ToString(), dashboardUser.ToString());

        bus.Published.OfType<SongSkippedEvent>()
            .Single()
            .SkippedByUserId.Should()
            .Be(dashboardUser.ToString());
    }

    [Fact]
    public async Task SkipAsync_raises_SongSkipped_with_an_empty_actor_when_nobody_resolves()
    {
        (MusicService sut, RecordingEventBus bus, _) = await BuildPlayingAsync(
            TrackJson("Song B", isPlaying: true)
        );

        await sut.SkipAsync(ChannelId.ToString(), "9999");

        bus.Published.OfType<SongSkippedEvent>().Single().SkippedByUserId.Should().BeEmpty();
    }

    [Fact]
    public async Task SkipAsync_raises_no_SongSkipped_when_nothing_is_playing()
    {
        (MusicService sut, RecordingEventBus bus, _) = await BuildPlayingAsync(
            currentTrackJson: null
        );

        Result ok = await sut.SkipAsync(ChannelId.ToString(), "4242");

        ok.IsSuccess.Should().BeTrue();
        bus.Published.OfType<SongSkippedEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task SkipAsync_raises_no_SongSkipped_when_the_channel_id_is_invalid()
    {
        (MusicService sut, RecordingEventBus bus, _) = Build(TrackJson("Song B", isPlaying: true));

        Result failed = await sut.SkipAsync("not-a-guid", "4242");

        failed.IsFailure.Should().BeTrue();
        bus.Published.OfType<SongSkippedEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task PlayContextAsync_publishes_state_on_success()
    {
        (MusicService sut, RecordingEventBus bus, _) = Build(
            TrackJson("Playlist Track", isPlaying: true)
        );

        bool ok = await sut.PlayContextAsync(ChannelId.ToString(), "spotify:playlist:xyz");

        ok.Should().BeTrue();
        bus.Published.OfType<PlaybackStateChangedEvent>()
            .Single()
            .TrackName.Should()
            .Be("Playlist Track");
    }

    /// <summary>
    /// S-PL9/S-PL11's provider-level proof: <c>PlayTrackOnceAsync</c> pushes the configured track onto
    /// Spotify's OWN live queue then skips straight to it — the real two-call sequence
    /// <c>music-sr.md</c>'s "play one track now without disturbing the context" primitive relies on —
    /// through the actual <see cref="SpotifyMusicProvider"/>, not a substitute.
    /// </summary>
    [Fact]
    public async Task PlayTrackOnceAsync_pushes_the_track_to_the_providers_queue_then_skips_to_it()
    {
        (MusicService sut, RecordingEventBus bus, FakeSpotifyHttpHandler handler) = Build(
            TrackJson("Intro Song", isPlaying: true)
        );

        Result ok = await sut.PlayTrackOnceAsync(ChannelId.ToString(), "spotify:track:intro-song");

        ok.IsSuccess.Should().BeTrue();
        handler
            .RequestSequence.Should()
            .ContainInOrder(
                "POST /v1/me/player/queue?uri=spotify%3Atrack%3Aintro-song",
                "POST /v1/me/player/next"
            );
        // The state-changed publish still fires, exactly like every other mutation — the dashboard/
        // overlay sees the interruption immediately.
        bus.Published.OfType<PlaybackStateChangedEvent>()
            .Single()
            .TrackName.Should()
            .Be("Intro Song");
    }

    [Fact]
    public async Task PlayAsync_publishes_nothing_when_no_channel_has_a_connected_provider()
    {
        MusicTestDbContext db = MusicTestDbContext.New();
        RecordingEventBus bus = new();
        MusicService sut = new(
            [],
            db,
            bus,
            new BlockedTrackService(db),
            DirectorRig.NewStore(out SongRequestQueueStore directorStore),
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

        Result ok = await sut.PlayAsync(ChannelId.ToString());

        ok.IsFailure.Should().BeTrue();
        bus.Published.Should().BeEmpty();
    }

    /// <summary>A service whose director already follows the owner's Spotify music, so a skip has something to act on.</summary>
    private static async Task<(
        MusicService Sut,
        RecordingEventBus Bus,
        FakeSpotifyHttpHandler Handler
    )> BuildPlayingAsync(string? currentTrackJson, Action<MusicTestDbContext>? seed = null)
    {
        SongRequestQueueStore store = new();
        (MusicService Sut, RecordingEventBus Bus, FakeSpotifyHttpHandler Handler) built = Build(
            currentTrackJson,
            new NowPlayingCache(),
            store,
            seed
        );
        await DirectorRig.Of(store).PlaySpotifyAsync(ChannelId);

        return built;
    }

    private static (MusicService Sut, RecordingEventBus Bus, FakeSpotifyHttpHandler Handler) Build(
        string? currentTrackJson
    ) => Build(currentTrackJson, new NowPlayingCache());

    private static (MusicService Sut, RecordingEventBus Bus, FakeSpotifyHttpHandler Handler) Build(
        string? currentTrackJson,
        INowPlayingCache nowPlayingCache
    ) => Build(currentTrackJson, nowPlayingCache, new SongRequestQueueStore());

    private static (MusicService Sut, RecordingEventBus Bus, FakeSpotifyHttpHandler Handler) Build(
        string? currentTrackJson,
        INowPlayingCache nowPlayingCache,
        SongRequestQueueStore queueStore,
        Action<MusicTestDbContext>? seed = null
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
        seed?.Invoke(db);
        db.SaveChanges();

        FakeIntegrationTokenVault vault = new(db);
        vault.SeedConnectedSpotify(ChannelId);

        FakeSpotifyHttpHandler handler = new() { CurrentTrackJson = currentTrackJson };
        SpotifyMusicProvider spotify = new(
            db,
            vault,
            new InMemoryIntegrationCapabilityStore(),
            new LastActiveSpotifyDeviceTracker(),
            new SpotifyRateLimitCooldowns(new NullActionRequiredChangeNotifier()),
            new SingleClientFactory(handler),
            TimeProvider.System,
            NullLogger<SpotifyMusicProvider>.Instance,
            NullSystemCredentialsProvider.Instance,
            new ConnectionRefreshGate(),
            new NullChannelCredentialsResolver(NullSystemCredentialsProvider.Instance),
            new OutboundSanctionAccessor()
        );

        RecordingEventBus bus = new();
        MusicService sut = new(
            [spotify],
            db,
            bus,
            new BlockedTrackService(db),
            queueStore,
            new NoOpSongRequestQueuePersistence(),
            NullLogger<MusicService>.Instance,
            new InMemoryIntegrationCapabilityStore(),
            PermissiveMusicConfigService.Instance,
            Substitute.For<ICurrencyAccountService>(),
            nowPlayingCache,
            new OutboundSanctionAccessor(),
            new UserIdentityService(
                db,
                Substitute.For<IServiceScopeFactory>(),
                TimeProvider.System,
                bus
            ),
            Substitute.For<IForeignLinkTitleLookup>(),
            DirectorRig.Of(queueStore).Registry,
            DirectorRig.Of(queueStore).Registry
        );
        return (sut, bus, handler);
    }

    /// <summary>
    /// Builds the service over a director that already plays the owner's own Spotify music, optionally paused,
    /// because pause and resume are director inputs: with nothing playing there is nothing to control.
    /// </summary>
    private static async Task<(
        MusicService Sut,
        RecordingEventBus Bus,
        FakeSpotifyHttpHandler Handler,
        DirectorRig Rig
    )> BuildOwnerMusicAsync(
        string currentTrackJson,
        bool paused,
        INowPlayingCache? cache = null,
        SongRequestQueueStore? queueStore = null
    )
    {
        SongRequestQueueStore store = queueStore ?? new SongRequestQueueStore();
        (MusicService sut, RecordingEventBus bus, FakeSpotifyHttpHandler handler) = Build(
            currentTrackJson,
            cache ?? new NowPlayingCache(),
            store
        );
        DirectorRig rig = DirectorRig.Of(store);
        await rig.Registry.SendAsync(ChannelId, new OutputAttached());
        await rig
            .Engines.EngineOf(ChannelId, EngineKind.Spotify)
            .EmitAsync(
                new EngineReport(EngineKind.Spotify, "spotify:track:x", true, 1_000, 200_000)
            );
        if (paused)
            await rig.Registry.SendAsync(ChannelId, new OwnerPause());

        return (sut, bus, handler, rig);
    }

    private static string TrackJson(string name, bool isPlaying) =>
        """
            {"item":{"name":"__NAME__","uri":"spotify:track:x","duration_ms":200000,"artists":[{"name":"Artist"}],"album":{"name":"Album","images":[]}},"is_playing":__PLAYING__,"progress_ms":1000}
            """.Replace("__NAME__", name).Replace("__PLAYING__", isPlaying ? "true" : "false");

    /// <summary>Round-trips plaintext unchanged — the mutation-publish tests exercise MusicService/SpotifyMusicProvider,
    /// not the envelope-encryption stack, which has its own dedicated tests elsewhere.</summary>
    private sealed class PassthroughTokenProtector : ITokenProtector
    {
        public Task<string> ProtectAsync(
            string plaintext,
            TokenProtectionContext context,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(plaintext);

        public Task<string?> TryUnprotectAsync(
            string? sealedEnvelope,
            TokenProtectionContext context,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(sealedEnvelope);
    }

    private sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    /// <summary>Stubs the Spotify Web API surface SpotifyMusicProvider calls: every player-mutation endpoint
    /// (play/pause/next/context) returns Spotify's real 204, and "currently playing" returns the configured
    /// canned track (or 204/no-content when null, Spotify's real "nothing playing" response).</summary>
    private sealed class FakeSpotifyHttpHandler : HttpMessageHandler
    {
        public string? CurrentTrackJson { get; set; }

        /// <summary>Counts real GET /me/player reads — the second Spotify round trip the assumed-outcome
        /// fast path exists to eliminate from Pause/Play's critical path when a fresh cache entry exists.</summary>
        public int NowPlayingReadCount { get; private set; }

        /// <summary>Every request this handler answered, in call order (method + absolute URL) — lets a
        /// test prove the exact SEQUENCE of provider calls a multi-step mutation issues (e.g.
        /// <c>PlayTrackOnceAsync</c>'s queue-push-then-skip), not just that "a call happened".</summary>
        public List<string> RequestSequence { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            RequestSequence.Add(
                $"{request.Method} {request.RequestUri!.AbsolutePath}{request.RequestUri!.Query}"
            );

            // The now-playing read is GET /me/player (full playback state). The transport writes go to
            // /me/player/play|pause|next, so a GET ending exactly in "/me/player" matches only the read.
            bool isNowPlayingRead =
                request.Method == HttpMethod.Get
                && request.RequestUri!.AbsolutePath.EndsWith(
                    "/me/player",
                    StringComparison.Ordinal
                );

            if (isNowPlayingRead)
            {
                NowPlayingReadCount++;
                HttpResponseMessage response = (CurrentTrackJson is null) switch
                {
                    true => new(HttpStatusCode.NoContent),
                    false => new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(
                            CurrentTrackJson,
                            Encoding.UTF8,
                            "application/json"
                        ),
                    },
                };
                return Task.FromResult(response);
            }

            // play / pause / next / queue / play-context — Spotify's real success response is 204.
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
        }
    }
}
