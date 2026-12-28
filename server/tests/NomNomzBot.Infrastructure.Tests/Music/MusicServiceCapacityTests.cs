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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Integrations;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Notifications;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Music;

/// <summary>
/// Proves the <c>MaxQueueSize</c>/<c>MaxRequestsPerUser</c> capacity gate inside
/// <see cref="MusicService"/>'s shared enqueue point (S067): a channel at its configured queue cap
/// refuses the next request with <c>QUEUE_FULL</c>, and a requester who already owns their configured
/// share of the queue is refused with <c>PER_USER_LIMIT</c> — in both cases before the provider is ever
/// pushed to, and without touching another requester's own room under the per-user cap.
/// </summary>
public sealed class MusicServiceCapacityTests
{
    private static readonly Guid ChannelId = Guid.Parse("0192a000-0000-7000-8000-0000000ad001");

    internal static string SearchJson(
        string id,
        int durationMs = 200000,
        bool isExplicit = false
    ) =>
        """
            {"tracks":{"items":[{"name":"Song __ID__","uri":"spotify:track:__ID__","duration_ms":__DUR__,"explicit":__EXP__,"artists":[{"name":"Artist"}],"album":{"name":"Album","images":[]}}]}}
            """.Replace("__ID__", id).Replace("__DUR__", durationMs.ToString()).Replace(
            "__EXP__",
            isExplicit ? "true" : "false"
        );

    [Fact]
    public async Task A_queue_at_its_configured_cap_refuses_the_next_request_before_pushing_it()
    {
        (MusicService sut, RecordingHttpHandler handler) = Build(
            new MusicConfigDto(true, "auto", 2, 50, true, true, "everyone")
        );

        (await RequestAsync(sut, handler, "a1", "viewer1")).IsSuccess.Should().BeTrue();
        (await RequestAsync(sut, handler, "a2", "viewer2")).IsSuccess.Should().BeTrue();

        int pushesBeforeThird = QueuePushCount(handler);
        Result third = await RequestAsync(sut, handler, "a3", "viewer3");

        third.IsFailure.Should().BeTrue();
        third.ErrorCode.Should().Be("QUEUE_FULL");
        QueuePushCount(handler)
            .Should()
            .Be(pushesBeforeThird, "a refused request must never reach the provider");
        (await sut.GetQueueAsync(ChannelId.ToString())).Queue.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_requester_at_their_per_user_cap_is_refused_while_another_requester_still_has_room()
    {
        (MusicService sut, RecordingHttpHandler handler) = Build(
            new MusicConfigDto(true, "auto", 50, 1, true, true, "everyone")
        );

        (await RequestAsync(sut, handler, "b1", "viewer1")).IsSuccess.Should().BeTrue();

        Result secondForSameViewer = await RequestAsync(sut, handler, "b2", "viewer1");
        secondForSameViewer.IsFailure.Should().BeTrue();
        secondForSameViewer.ErrorCode.Should().Be("PER_USER_LIMIT");

        // A different requester is nowhere near their own cap — the gate is per-owner, not a global lock.
        Result forAnotherViewer = await RequestAsync(sut, handler, "b3", "viewer2");
        forAnotherViewer.IsSuccess.Should().BeTrue();

        (await sut.GetQueueAsync(ChannelId.ToString()))
            .Queue.Select(q => q.TrackName)
            .Should()
            .Equal("Song b1", "Song b3");
    }

    [Fact]
    public async Task Two_people_with_one_name_on_two_platforms_each_have_their_own_user_cap()
    {
        MusicTestDbContext db = MusicTestDbContext.New();
        AddSamOnTwitchAndSamOnKick(db);
        (MusicService sut, RecordingHttpHandler handler) = Build(
            new MusicConfigDto(true, "auto", 50, 1, true, true, "everyone"),
            database: db
        );

        Result<MusicTrack> twitchFirst = await AskAsSamAsync(sut, handler, "t1", "twitch");
        Result<MusicTrack> twitchSecond = await AskAsSamAsync(sut, handler, "t2", "twitch");
        Result<MusicTrack> kickFirst = await AskAsSamAsync(sut, handler, "k1", "kick");
        Result<MusicTrack> kickSecond = await AskAsSamAsync(sut, handler, "k2", "kick");

        twitchFirst.IsSuccess.Should().BeTrue(twitchFirst.ErrorMessage);
        twitchSecond.ErrorCode.Should().Be("PER_USER_LIMIT");
        kickFirst.IsSuccess.Should().BeTrue(kickFirst.ErrorMessage);
        kickSecond.ErrorCode.Should().Be("PER_USER_LIMIT");
        (await sut.GetQueueAsync(ChannelId.ToString()))
            .Queue.Select(song => song.TrackName)
            .Should()
            .BeEquivalentTo("Song t1", "Song k1");
    }

    [Fact]
    public async Task A_namesake_on_another_platform_gets_a_fair_turn_of_their_own()
    {
        MusicTestDbContext db = MusicTestDbContext.New();
        AddSamOnTwitchAndSamOnKick(db);
        (MusicService sut, RecordingHttpHandler handler) = Build(
            new MusicConfigDto(true, "auto", 50, 5, true, true, "everyone"),
            database: db
        );

        await AskAsSamAsync(sut, handler, "t1", "twitch");
        await AskAsSamAsync(sut, handler, "t2", "twitch");
        await AskAsSamAsync(sut, handler, "k1", "kick");

        (await sut.GetQueueAsync(ChannelId.ToString()))
            .Queue.Select(song => song.TrackName)
            .Should()
            .Equal("Song t1", "Song k1", "Song t2");
    }

    /// <summary>Two different people who are both called Sam.</summary>
    internal static (Guid OnTwitch, Guid OnKick) AddSamOnTwitchAndSamOnKick(MusicTestDbContext db)
    {
        User onTwitch = new()
        {
            TwitchUserId = "twitch-sam",
            Username = "sam",
            UsernameNormalized = "sam",
            DisplayName = "Sam",
        };
        User onKick = new()
        {
            Username = "sam",
            UsernameNormalized = "sam",
            DisplayName = "Sam",
        };
        db.Users.AddRange(onTwitch, onKick);
        db.UserIdentities.Add(
            new()
            {
                UserId = onKick.Id,
                Provider = "kick",
                ProviderUserId = "kick-sam",
                ProviderUsername = "sam",
            }
        );
        db.SaveChanges();
        return (onTwitch.Id, onKick.Id);
    }

    internal static Task<Result<MusicTrack>> AskAsSamAsync(
        MusicService sut,
        RecordingHttpHandler handler,
        string trackId,
        string platform
    )
    {
        RouteTrack(handler, trackId);
        return sut.RequestTrackAsync(
            ChannelId.ToString(),
            $"song {trackId}",
            "Sam",
            requesterUserId: $"{platform}-sam",
            requesterPlatform: platform
        );
    }

    // POST only — a GET to the same path is the duplicate-check's own provider-queue probe (one per
    // admitted request, MusicService.CheckDuplicateAsync), not a push, and must not be counted as one.
    internal static int QueuePushCount(RecordingHttpHandler handler) =>
        handler.RequestUrls.Count(url =>
            url.StartsWith("POST", StringComparison.Ordinal)
            && url.Contains("/me/player/queue", StringComparison.Ordinal)
        );

    internal static async Task<Result> RequestAsync(
        MusicService sut,
        RecordingHttpHandler handler,
        string trackId,
        string requestedBy,
        int durationMs = 200000,
        bool isExplicit = false
    )
    {
        RouteTrack(handler, trackId, durationMs, isExplicit);
        return await sut.AddToQueueAsync(ChannelId.ToString(), $"song {trackId}", requestedBy);
    }

    /// <summary>Spotify finds this track and accepts it in its queue.</summary>
    internal static void RouteTrack(
        RecordingHttpHandler handler,
        string trackId,
        int durationMs = 200000,
        bool isExplicit = false
    )
    {
        handler.ClearRoutes();
        handler.RespondWhen(
            r => r.RequestUri!.AbsolutePath.EndsWith("/search", StringComparison.Ordinal),
            HttpStatusCode.OK,
            SearchJson(trackId, durationMs, isExplicit)
        );
        handler.RespondWhen(
            r =>
                r.Method == HttpMethod.Post
                && r.RequestUri!.AbsolutePath.EndsWith(
                    "/me/player/queue",
                    StringComparison.Ordinal
                ),
            HttpStatusCode.NoContent
        );
    }

    internal static (MusicService Sut, RecordingHttpHandler Handler) Build(
        MusicConfigDto config,
        ISongRequestQueueStore? store = null,
        MusicTestDbContext? database = null
    )
    {
        MusicTestDbContext db = database ?? MusicTestDbContext.New();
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

        RecordingHttpHandler handler = new();
        SpotifyMusicProvider spotify = new(
            db,
            vault,
            new InMemoryIntegrationCapabilityStore(),
            new LastActiveSpotifyDeviceTracker(),
            new SpotifyRateLimitCooldowns(new NullActionRequiredChangeNotifier()),
            new SingleHandlerClientFactory(handler),
            TimeProvider.System,
            NullLogger<SpotifyMusicProvider>.Instance,
            NullSystemCredentialsProvider.Instance,
            new ConnectionRefreshGate(),
            new NullChannelCredentialsResolver(NullSystemCredentialsProvider.Instance),
            new OutboundSanctionAccessor()
        );

        IMusicConfigService configService = Substitute.For<IMusicConfigService>();
        configService
            .GetConfigAsync(ChannelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(config));

        ISongRequestQueueStore directorStore = store ?? new SongRequestQueueStore();
        MusicService sut = new(
            [spotify],
            db,
            new RecordingEventBus(),
            new BlockedTrackService(db),
            directorStore,
            new NoOpSongRequestQueuePersistence(),
            NullLogger<MusicService>.Instance,
            new InMemoryIntegrationCapabilityStore(),
            configService,
            Substitute.For<ICurrencyAccountService>(),
            new NowPlayingCache(),
            new OutboundSanctionAccessor(),
            Substitute.For<IUserIdentityService>(),
            Substitute.For<IForeignLinkTitleLookup>(),
            DirectorRig.Of(directorStore).Registry,
            DirectorRig.Of(directorStore).Registry
        );
        return (sut, handler);
    }
}
