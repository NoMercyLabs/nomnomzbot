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
using FluentAssertions;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;
using static NomNomzBot.Infrastructure.Tests.Music.MusicServiceDirectorIntakeTests;

namespace NomNomzBot.Infrastructure.Tests.Music;

/// <summary>A person's waiting songs are found by our own person id, in every channel, and refunded once.</summary>
public sealed class MusicServicePersonRemovalTests
{
    private const string SharedName = "same name";
    private static readonly Guid Person = Guid.Parse("0192a000-0000-7000-8000-0000000f30aa");
    private static readonly Guid Other = Guid.Parse("0192a000-0000-7000-8000-0000000f30bb");
    private static readonly Guid SecondChannel = Guid.Parse("0192a000-0000-7000-8000-0000000f3002");

    [Fact]
    public async Task A_new_request_knows_the_person_behind_the_platform_account()
    {
        MusicTestDbContext db = MusicTestDbContext.New();
        db.UserIdentities.Add(
            new()
            {
                UserId = Person,
                Provider = AuthEnums.Platform.Kick,
                ProviderUserId = "4242",
                ProviderUsername = "kick_person",
            }
        );
        db.Users.Add(NewUser(Person, twitchId: null));
        db.Users.Add(NewUser(Other, twitchId: "4242"));
        await db.SaveChangesAsync();
        SongRequestQueueStore store = new();
        (MusicService sut, RecordingHttpHandler handler, _) = BuildSpotify(
            queueStore: store,
            database: db
        );
        handler.RespondWhen(
            request =>
                request.RequestUri!.AbsolutePath.EndsWith("/search", StringComparison.Ordinal),
            HttpStatusCode.OK,
            SearchJson("a1")
        );

        await sut.RequestTrackAsync(
            SpotifyChannel.ToString(),
            "song a1",
            SharedName,
            requesterUserId: "4242",
            requesterPlatform: AuthEnums.Platform.Kick
        );

        store
            .GetOrCreate(SpotifyChannel.ToString())
            .GetSnapshot()
            .Select(row => row.Item.RequesterUserId)
            .Should()
            .Equal(Person);
    }

    [Fact]
    public async Task Removes_and_refunds_only_that_persons_songs_in_every_channel()
    {
        (MusicService sut, ICurrencyAccountService accounts, ISongRequestQueueStore store) =
            MusicServiceQueueRefundTests.Build();
        string first = MusicServiceQueueRefundTests.ChannelId.ToString();
        string second = SecondChannel.ToString();
        Add(store, first, "spotify:track:mine1", 150, Person);
        Add(store, first, "spotify:track:theirs", 80, Other);
        Add(store, first, "spotify:track:unknown", 0, null);
        Add(store, second, "spotify:track:mine2", 60, Person);

        int removed = await sut.RemoveAllFromPersonAsync(Person);
        int again = await sut.RemoveAllFromPersonAsync(Person);

        (removed, again).Should().Be((2, 0));
        UrisOf(store, first).Should().Equal("spotify:track:theirs", "spotify:track:unknown");
        UrisOf(store, second).Should().BeEmpty();
        accounts
            .ReceivedCalls()
            .Select(call =>
                (
                    Channel: (Guid)call.GetArguments()[0]!,
                    Refund: (PostLedgerEntryCommand)call.GetArguments()[1]!
                )
            )
            .Select(call => (call.Channel, call.Refund.ViewerUserId, call.Refund.Amount))
            .Should()
            .BeEquivalentTo([
                (MusicServiceQueueRefundTests.ChannelId, Person, 150L),
                (SecondChannel, Person, 60L),
            ]);
    }

    [Fact]
    public async Task The_song_that_plays_now_leaves_the_queue_without_a_skip()
    {
        NowPlayingCache cache = new();
        RecordingEventBus bus = new();
        SongRequestQueueStore store = new();
        (MusicService sut, _, _) = BuildSpotify(cache, bus, queueStore: store);
        string channel = SpotifyChannel.ToString();
        Add(store, channel, "spotify:track:s1", 0, Person);
        Add(store, channel, "spotify:track:s2", 0, Other);
        MusicServiceSkipThroughDirectorTests.SeedNowPlaying(cache);

        int removed = await sut.RemoveAllFromPersonAsync(Person);

        removed.Should().Be(1);
        UrisOf(store, channel).Should().Equal("spotify:track:s2");
        bus.Published.OfType<SongSkippedEvent>().Should().BeEmpty();
        store.TryConsumeRetraction(channel, "spotify:track:s1").Should().BeFalse();
        bus.Published.OfType<SongRequestQueueChangedEvent>()
            .Should()
            .ContainSingle()
            .Which.Items.Should()
            .ContainSingle();
    }

    private static Domain.Identity.Entities.User NewUser(Guid id, string? twitchId) =>
        new()
        {
            Id = id,
            TwitchUserId = twitchId,
            Username = $"user_{id:N}",
            UsernameNormalized = $"user_{id:N}",
            DisplayName = SharedName,
        };

    private static void Add(
        ISongRequestQueueStore store,
        string channel,
        string uri,
        int cost,
        Guid? person
    ) =>
        store
            .GetOrCreate(channel)
            .Enqueue(
                SharedName,
                new(uri, uri, "Artist", null, 200_000, SharedName, cost, person, Code: "")
            );

    private static IEnumerable<string> UrisOf(ISongRequestQueueStore store, string channel) =>
        store.GetOrCreate(channel).GetSnapshot().Select(row => row.Item.TrackUri);
}
