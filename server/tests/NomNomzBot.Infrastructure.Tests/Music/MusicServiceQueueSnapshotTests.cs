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
using NomNomzBot.Application.Music.Services;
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
/// Proves every fair-queue mutation publishes <see cref="SongRequestQueueChangedEvent"/> carrying the FRESH
/// top-of-queue snapshot — add pushes the new entry, remove and skip-dequeue push the shrunken list — so the
/// standing <c>sr_queue</c> overlay widget re-renders from the event alone. Exercises the real
/// <see cref="SpotifyMusicProvider"/> path with only the HTTP transport stubbed, mirroring
/// <see cref="MusicServicePlaybackPublishTests"/>.
/// </summary>
public sealed class MusicServiceQueueSnapshotTests
{
    private static readonly Guid ChannelId = Guid.Parse("0192a000-0000-7000-8000-0000000f0002");

    [Fact]
    public async Task AddToQueue_publishes_the_snapshot_with_the_new_request()
    {
        (MusicService sut, RecordingEventBus bus) = Build();

        Result ok = await sut.AddToQueueAsync(ChannelId.ToString(), "spotify:track:q1", "viewer1");

        ok.IsSuccess.Should().BeTrue();
        SongRequestQueueChangedEvent changed = bus
            .Published.OfType<SongRequestQueueChangedEvent>()
            .Single();
        changed.BroadcasterId.Should().Be(ChannelId);
        SongRequestQueueSnapshotItem item = changed.Items.Should().ContainSingle().Subject;
        item.Title.Should().Be("Song Q");
        item.RequestedBy.Should().Be("viewer1");
        item.DurationSec.Should().Be(200);
        // The real speakable code the request was assigned — not the empty default a positional
        // 3-arg construction used to silently fall back to (S-MUSIC-4c).
        item.Code.Should().NotBeNullOrEmpty().And.HaveLength(SongCode.Length);
        // The accepted-request fact still rides its own event alongside the snapshot.
        bus.Published.OfType<SongRequestedEvent>().Single().TrackName.Should().Be("Song Q");
    }

    [Fact]
    public async Task AddToQueue_publishes_the_whole_track_with_the_request_fields()
    {
        (MusicService sut, RecordingEventBus bus) = Build();

        await sut.AddToQueueAsync(ChannelId.ToString(), "spotify:track:q1", "viewer1");

        SongRequestQueueSnapshotItem item = bus
            .Published.OfType<SongRequestQueueChangedEvent>()
            .Single()
            .Items.Single();
        item.TrackUri.Should().Be("spotify:track:q1");
        item.Artist.Should().Be("Artist");
        item.Album.Should().Be("Album");
        item.ImageUrl.Should().Be("https://i.scdn.co/image/ab67616d0000b273");
        item.Provider.Should().Be("spotify");
        item.DurationMs.Should().Be(200_000);
        item.Cost.Should().Be(0);
        item.RequestedBy.Should().Be("viewer1");
        item.Number.Should().Be(1);
    }

    [Fact]
    public async Task GetQueue_carries_the_same_track_fields_as_the_event()
    {
        (MusicService sut, _) = Build();
        await sut.AddToQueueAsync(ChannelId.ToString(), "spotify:track:q1", "viewer1");

        MusicQueueItem item = (await sut.GetQueueAsync(ChannelId.ToString())).Queue.Single();

        item.TrackUri.Should().Be("spotify:track:q1");
        item.Album.Should().Be("Album");
        item.Provider.Should().Be("spotify");
        item.ImageUrl.Should().Be("https://i.scdn.co/image/ab67616d0000b273");
        item.Number.Should().Be(1);
    }

    [Fact]
    public async Task Snapshot_numbers_entries_from_one_in_play_order()
    {
        (MusicService sut, _) = Build();
        await sut.AddToQueueAsync(ChannelId.ToString(), "spotify:track:q1", "viewer1");
        await sut.AddToQueueAsync(ChannelId.ToString(), "spotify:track:q2", "viewer2");

        IReadOnlyList<SongRequestQueueSnapshotItem> items = sut.SnapshotQueue(ChannelId.ToString());

        items
            .Select(i => i.Number)
            .Should()
            .Equal(QueueNumbering.NumberOf(0), QueueNumbering.NumberOf(1));
        items.Select(i => i.Number).Should().Equal(1, 2);
    }

    [Fact]
    public async Task RemoveFromQueue_publishes_the_shrunken_snapshot()
    {
        (MusicService sut, RecordingEventBus bus) = Build();
        await sut.AddToQueueAsync(ChannelId.ToString(), "spotify:track:q1", "viewer1");

        bool removed = await sut.RemoveFromQueueAsync(ChannelId.ToString(), 0);

        removed.Should().BeTrue();
        SongRequestQueueChangedEvent last = bus
            .Published.OfType<SongRequestQueueChangedEvent>()
            .Last();
        last.Items.Should().BeEmpty();
        bus.Published.OfType<SongRequestQueueChangedEvent>().Should().HaveCount(2);
    }

    [Fact]
    public async Task RemoveFromQueue_on_an_empty_queue_publishes_nothing()
    {
        (MusicService sut, RecordingEventBus bus) = Build();

        bool removed = await sut.RemoveFromQueueAsync(ChannelId.ToString(), 0);

        removed.Should().BeFalse();
        bus.Published.OfType<SongRequestQueueChangedEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task Skip_republishes_the_snapshot_and_leaves_the_entry_pending_until_playback_confirms()
    {
        (MusicService sut, RecordingEventBus bus) = Build(out SongRequestQueueStore store);
        // The owner's own song plays and the request waits behind it; a request that merely waits to
        // start (director Starting) would have its skip ignored.
        await DirectorRig.Of(store).PlaySpotifyAsync(ChannelId);
        await sut.AddToQueueAsync(ChannelId.ToString(), "spotify:track:q1", "viewer1");

        (await sut.SkipAsync(ChannelId.ToString(), "4242")).IsSuccess.Should().BeTrue();

        // The request already sits in the provider's own queue, so a skip only advances the provider —
        // the entry leaves OUR queue when the live playback state confirms it is the track now playing
        // (SongRequestQueueReconciler), never on the optimistic assumption that the skip landed.
        bus.Published.OfType<SongRequestQueueChangedEvent>().Should().HaveCount(2);
        bus.Published.OfType<SongRequestQueueChangedEvent>()
            .Last()
            .Items.Should()
            .ContainSingle(i => i.Title == "Song Q");
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task GetQueue_marks_a_YouTube_request_as_waiting_for_the_Music_Player_only_while_no_player_page_is_open(
        bool playerOpen,
        bool youTubeWaits
    )
    {
        IMusicProvider youTube = Substitute.For<IMusicProvider, IMusicProviderPlayerGate>();
        youTube.Provider.Returns("youtube");
        ((IMusicProviderPlayerGate)youTube)
            .HasPlayerAsync(ChannelId, Arg.Any<CancellationToken>())
            .Returns(playerOpen);
        (MusicService sut, _) = Build(out SongRequestQueueStore store, youTube);
        FairQueue<SongRequestEntry> queue = store.GetOrCreate(ChannelId.ToString());
        queue.Enqueue("viewer1", QueuedEntry("https://www.youtube.com/watch?v=abc", "Video"));
        queue.Enqueue("viewer2", QueuedEntry("spotify:track:q1", "Song"));

        MusicQueue result = await sut.GetQueueAsync(ChannelId.ToString());

        result
            .Queue.Select(i => (i.TrackName, i.WaitsForMusicPlayer))
            .Should()
            .Equal(("Video", youTubeWaits), ("Song", false));
    }

    private static SongRequestEntry QueuedEntry(string uri, string title) =>
        new(uri, title, "Artist", null, 200_000, "viewer", 0, null, "");

    private static (MusicService Sut, RecordingEventBus Bus) Build() => Build(out _);

    private static (MusicService Sut, RecordingEventBus Bus) Build(
        out SongRequestQueueStore store,
        IMusicProvider? extraProvider = null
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
        MusicService sut = new(
            extraProvider is null ? [spotify] : [spotify, extraProvider],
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
        store = directorStore;
        return (sut, bus);
    }

    /// <summary>Stubs the Spotify surface these flows touch: search returns one canned track (the request the
    /// fair queue records), currently-playing returns "nothing playing" (204), every mutation returns 204.</summary>
    private sealed class QueueFakeSpotifyHandler : HttpMessageHandler
    {
        private int _searches;

        private static string SearchJson(int n) =>
            $$$"""
                {"tracks":{"items":[{"name":"Song Q","uri":"spotify:track:q{{{n}}}","duration_ms":200000,"artists":[{"name":"Artist"}],"album":{"name":"Album","images":[]}}]}}
                """;

        private static string TrackJson(string id) =>
            $$$"""
                {"id":"{{{id}}}","name":"Song Q","uri":"spotify:track:{{{id}}}","duration_ms":200000,"artists":[{"name":"Artist"}],"album":{"name":"Album","images":[{"url":"https://i.scdn.co/image/ab67616d0000b273","height":640,"width":640}]}}
                """;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            string path = request.RequestUri!.AbsolutePath;
            // A pasted spotify:track: URI is looked up by id (the track answers under its own id), not searched.
            int tracksAt = path.LastIndexOf("/tracks/", StringComparison.Ordinal);
            string? body = path.EndsWith("/search", StringComparison.Ordinal) switch
            {
                true => SearchJson(Interlocked.Increment(ref _searches)),
                false => tracksAt >= 0 ? TrackJson(path[(tracksAt + "/tracks/".Length)..]) : null,
            };

            HttpResponseMessage response = (body is null) switch
            {
                true => new HttpResponseMessage(HttpStatusCode.NoContent),
                false => new(HttpStatusCode.OK)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json"),
                },
            };
            return Task.FromResult(response);
        }
    }
}
