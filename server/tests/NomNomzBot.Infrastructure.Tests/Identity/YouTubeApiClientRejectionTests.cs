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
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Contracts.YouTube;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Events;
using NomNomzBot.Infrastructure.Community;
using NomNomzBot.Infrastructure.Tests.Music;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Proves the YouTube music, stats, clip and members clients hand a 401 to the token vault like the live chat
/// client does: the connection flips to needs_reauth and the owner gets one prompt. A quota 403 changes
/// nothing. The vault is the real one over the real crypto stack.
/// </summary>
public sealed class YouTubeApiClientRejectionTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000e3b01");
    private const string Token = ProviderTokenRejectionTests.YouTubeToken;
    private const string Unauthorized = """{"error":{"code":401}}""";

    private static Task<ProviderTokenRejectionTests.Rig> BuildRigAsync() =>
        ProviderTokenRejectionTests.BuildAsync(AuthEnums.IntegrationProvider.YouTube, Token);

    private static IYouTubeAccessTokenProvider TokensFor(Guid broadcasterId)
    {
        IYouTubeAccessTokenProvider tokens = Substitute.For<IYouTubeAccessTokenProvider>();
        tokens.GetAccessTokenAsync(broadcasterId, Arg.Any<CancellationToken>()).Returns(Token);
        return tokens;
    }

    private static async Task AssertFlippedOnceAsync(ProviderTokenRejectionTests.Rig rig)
    {
        (await ProviderTokenRejectionTests.StoredAsync(rig))
            .Status.Should()
            .Be(AuthEnums.IntegrationStatus.NeedsReauth);
        rig.Bus.Published.OfType<IntegrationNeedsReauthEvent>()
            .Single()
            .ConnectionId.Should()
            .Be(rig.ConnectionId);
    }

    [Fact]
    public async Task Music_401_FlipsTheConnectionToNeedsReauth()
    {
        ProviderTokenRejectionTests.Rig rig = await BuildRigAsync();
        RecordingHttpHandler http = new();
        http.RespondWhen(_ => true, HttpStatusCode.Unauthorized, Unauthorized);
        IApplicationDbContext database = MusicTestDbContext.New();
        FakeIntegrationTokenVault vault = new(database);
        vault.SeedConnectedYouTube(Channel, Token);
        Infrastructure.Music.YouTubeMusicProvider youtube = YouTubeProviderFactory.Create(
            handler: http,
            db: database,
            vault: vault,
            rejections: rig.Rejections
        );

        await youtube.ListPlaylistsAsync(Channel, "youtube");
        await youtube.ListPlaylistsAsync(Channel, "youtube");

        await AssertFlippedOnceAsync(rig);
    }

    [Fact]
    public async Task Stats_401_FlipsTheConnectionToNeedsReauth()
    {
        ProviderTokenRejectionTests.Rig rig = await BuildRigAsync();
        RecordingHttpHandler http = new();
        http.RespondWhen(_ => true, HttpStatusCode.Unauthorized, Unauthorized);
        YouTubeChannelStatsService stats = new(
            new SingleHandlerClientFactory(http),
            TokensFor(Channel),
            Substitute.For<IYouTubeQuotaBudget>(),
            Substitute.For<ICacheService>(),
            NullLogger<YouTubeChannelStatsService>.Instance,
            rig.Rejections
        );

        await stats.GetSubscriberCountAsync(Channel);
        await stats.GetSubscriberCountAsync(Channel);

        await AssertFlippedOnceAsync(rig);
    }

    [Fact]
    public async Task Stats_403ThatIsAQuota_ChangesNothing()
    {
        ProviderTokenRejectionTests.Rig rig = await BuildRigAsync();
        RecordingHttpHandler http = new();
        http.RespondWhen(
            _ => true,
            HttpStatusCode.Forbidden,
            """{"error":{"errors":[{"reason":"quotaExceeded"}]}}"""
        );
        YouTubeChannelStatsService stats = new(
            new SingleHandlerClientFactory(http),
            TokensFor(Channel),
            Substitute.For<IYouTubeQuotaBudget>(),
            Substitute.For<ICacheService>(),
            NullLogger<YouTubeChannelStatsService>.Instance,
            rig.Rejections
        );

        await stats.GetSubscriberCountAsync(Channel);

        (await ProviderTokenRejectionTests.StoredAsync(rig))
            .Status.Should()
            .NotBe(AuthEnums.IntegrationStatus.NeedsReauth);
        rig.Bus.Published.OfType<IntegrationNeedsReauthEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task Members_401_FlipsTheConnectionToNeedsReauth()
    {
        ProviderTokenRejectionTests.Rig rig = await BuildRigAsync();
        RecordingHttpHandler http = new();
        http.RespondWhen(_ => true, HttpStatusCode.Unauthorized, Unauthorized);
        YouTubeMembersService members = new(
            new SingleHandlerClientFactory(http),
            TokensFor(Channel),
            Substitute.For<ICacheService>(),
            NullLogger<YouTubeMembersService>.Instance,
            rig.Rejections
        );

        await members.GetMemberCountAsync(Channel);
        await members.GetMemberCountAsync(Channel);

        await AssertFlippedOnceAsync(rig);
    }

    [Fact]
    public async Task ClipUpload_401_FlipsTheConnectionToNeedsReauth()
    {
        ProviderTokenRejectionTests.Rig rig = await BuildRigAsync();
        ITwitchClipsApi clips = Substitute.For<ITwitchClipsApi>();
        clips
            .GetClipsByIdsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TwitchClip>>([ClipOf("555001")]));
        clips
            .GetClipDownloadUrlsAsync(
                Channel,
                "555001",
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success<IReadOnlyList<TwitchClipDownload>>([
                    new TwitchClipDownload("clip-1", "https://clips.example/funny.mp4", null),
                ])
            );
        ClipThenUnauthorizedHandler http = new();
        YouTubeClipUploadService upload = new(
            new SingleHandlerClientFactory(http),
            TokensFor(Channel),
            clips,
            Substitute.For<ICacheService>(),
            TimeProvider.System,
            NullLogger<YouTubeClipUploadService>.Instance,
            rig.Rejections
        );

        Result<YouTubeClipUploadDto> result = await upload.UploadAsync(
            Channel,
            "clip-1",
            new("A clip", "words", null)
        );
        await upload.UploadAsync(Channel, "clip-1", new("A clip", "words", null));

        result.Value.Outcome.Should().Be(YouTubeClipUploadOutcome.NotAllowed);
        await AssertFlippedOnceAsync(rig);
    }

    private static TwitchClip ClipOf(string broadcasterId) =>
        new(
            "clip-1",
            "https://clips.twitch.tv/FunnyClip",
            "https://clips.twitch.tv/embed?clip=FunnyClip",
            broadcasterId,
            "SampleStreamer",
            "100000042",
            "SampleViewer",
            "v1",
            "g1",
            "en",
            "The funny moment",
            12,
            new(2026, 11, 9, 18, 0, 0, TimeSpan.Zero),
            "https://clips.example/thumb.jpg",
            28.5,
            null,
            false
        );

    private sealed class ClipThenUnauthorizedHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(
                (request.RequestUri!.Host == "clips.example") switch
                {
                    true => new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new ByteArrayContent([1, 2, 3, 4]),
                    },
                    false => new HttpResponseMessage(HttpStatusCode.Unauthorized)
                    {
                        Content = new StringContent(Unauthorized),
                    },
                }
            );
    }
}
