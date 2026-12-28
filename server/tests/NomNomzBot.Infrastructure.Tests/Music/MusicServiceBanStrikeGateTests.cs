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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Infrastructure.Integrations;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Music;

/// <summary>
/// The old bot refused song requests from a person who had banned 10 or more songs (SongRequest.cs
/// CheckUserBannedSongs). A person below that is not refused, and the refused request never reaches the
/// music provider.
/// </summary>
public sealed class MusicServiceBanStrikeGateTests
{
    private static readonly Guid ChannelId = Guid.Parse("0192a000-0000-7000-8000-000000007812");

    [Fact]
    public async Task A_person_with_ten_bans_is_refused_before_the_provider_is_asked()
    {
        IMusicProvider provider = Provider();
        MusicService sut = Build(provider, bansByModOne: SongBanStrikes.RequestsRefusedFrom);

        Result<MusicTrack> result = await sut.RequestTrackAsync(
            ChannelId.ToString(),
            "never gonna give you up",
            "viewer1",
            requesterUserId: "mod-1"
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("SR_REVOKED");
        result.ErrorMessage.Should().Be("Stop requesting songs, your permission has been revoked");
        await provider.DidNotReceiveWithAnyArgs().SearchAsync(default, default!, default);
    }

    [Fact]
    public async Task A_person_with_nine_bans_and_a_person_with_no_bans_are_not_refused()
    {
        IMusicProvider provider = Provider();
        MusicService sut = Build(provider, bansByModOne: SongBanStrikes.RequestsRefusedFrom - 1);

        Result<MusicTrack> nineBans = await sut.RequestTrackAsync(
            ChannelId.ToString(),
            "never gonna give you up",
            "viewer1",
            requesterUserId: "mod-1"
        );
        Result<MusicTrack> noBans = await sut.RequestTrackAsync(
            ChannelId.ToString(),
            "never gonna give you up",
            "viewer2",
            requesterUserId: "someone-else"
        );

        nineBans.ErrorCode.Should().NotBe("SR_REVOKED");
        noBans.ErrorCode.Should().NotBe("SR_REVOKED");
        await provider.ReceivedWithAnyArgs(2).SearchAsync(default, default!, default);
    }

    // Kick and Twitch both number their accounts, so one id can belong to two different people.
    [Theory]
    [InlineData(5, 5, "twitch", false)]
    [InlineData(5, 5, "kick", false)]
    [InlineData(0, 10, "kick", true)]
    [InlineData(0, 10, "twitch", false)]
    [InlineData(10, 0, "kick", false)]
    public async Task Bans_count_against_one_account_on_one_platform(
        int twitchBans,
        int kickBans,
        string askedOn,
        bool refused
    )
    {
        IMusicProvider provider = Provider();
        MusicService sut = Build(provider, bansByModOne: twitchBans, kickBans, "7");

        Result<MusicTrack> result = await sut.RequestTrackAsync(
            ChannelId.ToString(),
            "never gonna give you up",
            "viewer1",
            requesterUserId: "7",
            requesterPlatform: askedOn
        );

        (result.ErrorCode == "SR_REVOKED").Should().Be(refused);
    }

    private static IMusicProvider Provider()
    {
        IMusicProvider provider = Substitute.For<IMusicProvider>();
        provider.Provider.Returns("spotify");
        provider
            .ResolveTrackAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((null, MusicProviderFailureReason.None));
        provider
            .SearchAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(((IReadOnlyList<TrackInfo>)[], MusicProviderFailureReason.None));
        return provider;
    }

    private static MusicService Build(
        IMusicProvider provider,
        int bansByModOne,
        int kickBans = 0,
        string moderator = "mod-1"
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
        for (int i = 0; i < bansByModOne; i++)
        {
            db.BlockedTracks.Add(
                new()
                {
                    BroadcasterId = ChannelId,
                    Provider = "spotify",
                    TrackUri = $"spotify:track:banned{i}",
                    Title = $"Banned {i}",
                    BlockedByUserId = SongBanStrikes.BlockerKey("twitch", moderator),
                }
            );
        }
        for (int i = 0; i < kickBans; i++)
        {
            db.BlockedTracks.Add(
                new()
                {
                    BroadcasterId = ChannelId,
                    Provider = "spotify",
                    TrackUri = $"spotify:track:kickbanned{i}",
                    Title = $"Kick banned {i}",
                    BlockedByUserId = SongBanStrikes.BlockerKey("kick", moderator),
                }
            );
        }
        db.SaveChanges();

        return new MusicService(
            [provider],
            db,
            new RecordingEventBus(),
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
    }
}
