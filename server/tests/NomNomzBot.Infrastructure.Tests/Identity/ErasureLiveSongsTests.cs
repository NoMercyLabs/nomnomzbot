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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Music.Entities;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Integrations;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Music;
using NSubstitute;
using static NomNomzBot.Infrastructure.Tests.Music.PlaybackDirectorTestKit;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>An erasure takes the person's waiting songs out of the running bot, refunds them once and counts them.</summary>
public sealed class ErasureLiveSongsTests
{
    private const string MySong = "spotify:track:mine1";
    private const string MyOtherSong = "spotify:track:mine2";
    private const string TheirSong = "spotify:track:theirs";
    private const string PersonName = "Twitch Person";

    private static readonly string Channel = SharedPlatformIdFixture.Channel.ToString();
    private static readonly Guid Other = Guid.Parse("0192a000-0000-7000-8000-0000000f30bb");

    [Fact]
    public async Task Only_the_songs_of_the_person_leave_the_queue_and_each_is_refunded_once()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        SongRequestQueueStore store = new();
        await SeedQueueAsync(people, store, mine: 150, myOther: 60);

        Result<ErasureRequestDto> erased = await ErasureOver(people, store, failingSync: 0)
            .RequestErasureAsync(RequestFor(people));

        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        LiveUris(store).Should().Equal(TheirSong);
        (await StoredUrisAsync(people)).Should().Equal(TheirSong);
        (await RefundsAsync(people)).Should().Equal(60, 150);
        (await people.Db.ComplianceAuditLogs.SingleAsync())
            .TablesAffected.Should()
            .Contain("SongRequestQueueItems");
    }

    [Fact]
    public async Task The_preview_counts_the_songs_that_the_erasure_reports()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        SongRequestQueueStore store = new();
        await SeedQueueAsync(people, store, mine: 0, myOther: 0);
        ErasureService erasure = ErasureOver(people, store, failingSync: 0);

        Result<ErasurePreviewDto> preview = await erasure.PreviewErasureAsync(
            new(people.TwitchPerson, BroadcasterId: null)
        );
        Result<ErasureRequestDto> erased = await erasure.RequestErasureAsync(RequestFor(people));

        preview
            .Value.Categories.Should()
            .ContainSingle(category => category.CategoryKey == "gdpr_erasure_category_records")
            .Which.RowCount.Should()
            .Be(2);
        erased.Value.RowsAffected.Should().Be(preview.Value.TotalRows);
    }

    [Fact]
    public async Task A_failed_removal_changes_no_stored_data_and_a_second_try_refunds_no_song_twice()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        SongRequestQueueStore store = new();
        await SeedQueueAsync(people, store, mine: 150, myOther: 60);

        Result<ErasureRequestDto> failed = await ErasureOver(people, store, failingSync: 2)
            .RequestErasureAsync(RequestFor(people));

        failed.IsFailure.Should().BeTrue();
        ErasureRequest request = await people.Db.ErasureRequests.AsNoTracking().SingleAsync();
        request.Status.Should().Be(ErasureRequestStatus.Failed);
        request
            .FailureReason.Should()
            .Be(
                "What this person still has running in the bot could not be stopped, so no stored data was erased. Run the erasure again."
            );
        User person = await people.Db.Users.AsNoTracking().SingleAsync();
        (person.DisplayName, person.IsAnonymized).Should().Be((PersonName, false));
        LiveUris(store).Should().BeEquivalentTo(TheirSong, MyOtherSong);
        (await StoredUrisAsync(people)).Should().BeEquivalentTo(TheirSong, MyOtherSong);
        (await RefundsAsync(people)).Should().Equal(150);

        Result<ErasureRequestDto> again = await ErasureOver(people, store, failingSync: 0)
            .RetryErasureAsync(request.Id);

        again.IsSuccess.Should().BeTrue(again.ErrorMessage);
        LiveUris(store).Should().Equal(TheirSong);
        (await StoredUrisAsync(people)).Should().Equal(TheirSong);
        (await RefundsAsync(people)).Should().Equal(60, 150);
    }

    [Fact]
    public async Task The_playing_song_of_the_person_plays_on_without_a_name()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        SongRequestQueueStore store = new();
        await SeedQueueAsync(people, store, mine: 0, myOther: 0);
        FakeEngine spotify = await PlayAsync(store, MySong);
        store.SetPlayingRequest(Channel, Entry(MySong, PersonName, 0, people.TwitchPerson));
        store.SetInFlight(Channel, Entry(MySong, PersonName, 0, people.TwitchPerson));
        int calls = spotify.Calls.Count;

        await ErasureOver(people, store, failingSync: 0).RequestErasureAsync(RequestFor(people));

        PlaybackState state = StateOf(store);
        state.Kind.Should().Be(PlaybackStateKind.Playing);
        state.Item!.Uri.Should().Be(MySong);
        state.Item.ToString().Should().NotContain(PersonName);
        state.Item.RequesterUserId.Should().BeNull();
        store.GetPlayingRequest(Channel).Should().BeNull();
        store.GetInFlight(Channel).Should().BeNull();
        spotify.Calls.Count.Should().Be(calls);
    }

    [Fact]
    public async Task Previous_brings_the_song_back_but_not_the_name()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        SongRequestQueueStore store = new();
        await SeedQueueAsync(people, store, mine: 0, myOther: 0);
        FakeEngine spotify = await PlayAsync(store, MySong);
        await spotify.EmitAsync(new TrackEnded(EngineKind.Spotify, MySong));
        await spotify.EmitAsync(Playing(TheirSong));
        await ErasureOver(people, store, failingSync: 0).RequestErasureAsync(RequestFor(people));

        await DirectorRig
            .Of(store)
            .Registry.SendAsync(SharedPlatformIdFixture.Channel, new OwnerPrevious());

        StateOf(store).Item!.Uri.Should().Be(MySong);
        StateOf(store).Item!.ToString().Should().NotContain(PersonName);
        store
            .GetOrCreate(Channel)
            .GetSnapshot()
            .Select(row => (row.Item.TrackUri, row.Item.RequestedBy, row.OwnerKey))
            .Should()
            .Equal((MySong, "", ""), (TheirSong, "someone", "someone"));
    }

    [Fact]
    public async Task A_refused_request_of_the_person_cannot_be_permitted_any_more()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        SongRequestQueueStore store = new();
        RefusedSongRequestStore refused = new();
        refused.Remember(Channel, RefusedFrom(AuthEnums.Platform.Twitch, PersonName));
        refused.Remember(Channel, RefusedFrom(AuthEnums.Platform.Kick, "Kick Person"));

        await ErasureOver(people, store, failingSync: 0, refused)
            .RequestErasureAsync(RequestFor(people));

        refused.Take(Channel, PersonName).Should().BeNull();
        refused.Take(Channel, "Kick Person")!.RequestedBy.Should().Be("Kick Person");
    }

    [Fact]
    public async Task A_removed_request_of_the_person_cannot_be_put_back_any_more()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        RemovedSongRequestStore removed = new();
        SongRequestEntry mine = Entry(MySong, PersonName, 0, people.TwitchPerson);
        SongRequestEntry theirs = Entry(TheirSong, "someone", 0, Other);
        removed.Remember(Channel, new(mine with { Code = "MINE" }, PersonName, 0, false, null));
        removed.Remember(Channel, new(theirs with { Code = "ELSE" }, "someone", 1, false, null));

        await ErasureOver(people, new(), failingSync: 0, removed: removed)
            .RequestErasureAsync(RequestFor(people));

        removed.Take(Channel, "MINE").Should().BeNull();
        removed.Take(Channel, "ELSE")!.Entry.RequestedBy.Should().Be("someone");
    }

    private static RefusedSongRequest RefusedFrom(string platform, string name) =>
        new(
            name,
            SharedPlatformIdFixture.SharedId,
            platform,
            new()
            {
                TrackName = "Long song",
                Artist = "Artist",
                Album = "Album",
                TrackUri = MySong,
                Provider = "spotify",
            },
            "TRACK_TOO_LONG"
        );

    private static async Task<FakeEngine> PlayAsync(SongRequestQueueStore store, string uri)
    {
        DirectorRig rig = DirectorRig.Of(store);
        await rig.Registry.SendAsync(SharedPlatformIdFixture.Channel, new OutputAttached());
        FakeEngine spotify = rig.Engines.EngineOf(
            SharedPlatformIdFixture.Channel,
            EngineKind.Spotify
        );
        await spotify.EmitAsync(Playing(uri));
        return spotify;
    }

    private static EngineReport Playing(string uri) =>
        new(EngineKind.Spotify, uri, true, 1_000, 200_000);

    private static PlaybackState StateOf(SongRequestQueueStore store) =>
        DirectorRig.Of(store).Registry.StateOf(SharedPlatformIdFixture.Channel);

    private static RequestErasureRequest RequestFor(SharedPlatformIdFixture people) =>
        new(people.TwitchPerson, null, "self_service", "deployment");

    private static async Task SeedQueueAsync(
        SharedPlatformIdFixture people,
        SongRequestQueueStore store,
        int mine,
        int myOther
    )
    {
        people.Db.CurrencyConfigs.Add(
            new() { BroadcasterId = SharedPlatformIdFixture.Channel, IsEnabled = true }
        );
        await people.Db.SaveChangesAsync();
        FairQueue<SongRequestEntry> queue = store.GetOrCreate(Channel);
        queue.Append(PersonName, Entry(MySong, PersonName, mine, people.TwitchPerson));
        queue.Append("someone", Entry(TheirSong, "someone", 0, Other));
        queue.Append(PersonName, Entry(MyOtherSong, PersonName, myOther, people.TwitchPerson));
        await new SongRequestQueuePersistence(people.Db).SyncAsync(
            Channel,
            queue.GetSnapshot(),
            CancellationToken.None
        );
    }

    private static SongRequestEntry Entry(string uri, string name, int cost, Guid person) =>
        new(uri, uri, "Artist", null, 200_000, name, cost, person, Code: "");

    private static ErasureService ErasureOver(
        SharedPlatformIdFixture people,
        SongRequestQueueStore store,
        int failingSync,
        RefusedSongRequestStore? refused = null,
        RemovedSongRequestStore? removed = null
    )
    {
        MusicService music = new(
            [],
            people.Db,
            people.Bus,
            new BlockedTrackService(people.Db),
            store,
            new FailingPersistence(new SongRequestQueuePersistence(people.Db), failingSync),
            NullLogger<MusicService>.Instance,
            new InMemoryIntegrationCapabilityStore(),
            PermissiveMusicConfigService.Instance,
            people.Wallets,
            new NowPlayingCache(),
            new OutboundSanctionAccessor(),
            Substitute.For<IUserIdentityService>(),
            Substitute.For<IForeignLinkTitleLookup>(),
            DirectorRig.Of(store).Registry,
            DirectorRig.Of(store).Registry
        );
        return people.Erasure(
            TimeProvider.System,
            new PersonLiveSongs(
                music,
                people.Db,
                store,
                DirectorRig.Of(store).Registry,
                refused ?? new(),
                removed ?? new()
            )
        );
    }

    private static IEnumerable<string> LiveUris(SongRequestQueueStore store) =>
        store.GetOrCreate(Channel).GetSnapshot().Select(row => row.Item.TrackUri);

    private static Task<List<string>> StoredUrisAsync(SharedPlatformIdFixture people) =>
        people
            .Db.Set<SongRequestQueueItem>()
            .AsNoTracking()
            .Select(row => row.TrackUri)
            .ToListAsync();

    private static Task<List<long>> RefundsAsync(SharedPlatformIdFixture people) =>
        people
            .Db.Set<CurrencyLedgerEntry>()
            .AsNoTracking()
            .Where(entry => entry.ViewerUserId == people.TwitchPerson && entry.Amount > 0)
            .Select(entry => entry.Amount)
            .Order()
            .ToListAsync();

    /// <summary>The real persistence, of which one save (counted from 1) fails.</summary>
    private sealed class FailingPersistence(ISongRequestQueuePersistence inner, int failingSync)
        : ISongRequestQueuePersistence
    {
        private int _syncs;

        public Task SyncAsync(
            string broadcasterId,
            IReadOnlyList<(SongRequestEntry Item, int Rank, string OwnerKey)> snapshot,
            CancellationToken cancellationToken,
            SongRequestEntry? inFlight = null
        ) =>
            (++_syncs == failingSync) switch
            {
                true => throw new InvalidOperationException("The database is locked."),
                false => inner.SyncAsync(broadcasterId, snapshot, cancellationToken, inFlight),
            };

        public Task<SongRequestQueueRestoreResult> LoadForRestoreAsync(
            TimeSpan freshnessWindow,
            CancellationToken cancellationToken
        ) => inner.LoadForRestoreAsync(freshnessWindow, cancellationToken);
    }
}
