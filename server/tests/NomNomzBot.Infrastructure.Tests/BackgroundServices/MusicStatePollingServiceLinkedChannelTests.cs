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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.BackgroundServices;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Music;
using NomNomzBot.Infrastructure.Tests.Platform;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.BackgroundServices;

/// <summary>Music is one per streamer: the player is polled on the main channel only.</summary>
public sealed partial class MusicStatePollingServiceTests
{
    [Fact]
    public async Task A_linked_channel_with_its_own_connection_does_not_poll_the_player_a_second_time()
    {
        MusicTestDbContext db = MusicTestDbContext.New();
        AddConnectedChannel(
            db,
            LinkedChannelsDatabase.Twitch,
            LinkedChannelsDatabase.Streamer,
            AuthEnums.Platform.Twitch
        );
        AddConnectedChannel(
            db,
            LinkedChannelsDatabase.YouTube,
            LinkedChannelsDatabase.Streamer,
            AuthEnums.Platform.YouTube
        );
        AddConnectedChannel(
            db,
            LinkedChannelsDatabase.UnlinkedYouTube,
            Guid.NewGuid(),
            AuthEnums.Platform.YouTube
        );
        await db.SaveChangesAsync();
        FakeMusicService music = new();
        MusicStatePollingService sut = new(
            new PollerScopeFactory(db, music, new RegisteredSpotifyStub()),
            new RecordingEventBus(),
            new FakeTimeProvider(T0),
            Substitute.For<IChannelRegistry>(),
            Substitute.For<IEngineFeed>(),
            new DetachedWork(NullLogger<DetachedWork>.Instance),
            NullLogger<MusicStatePollingService>.Instance
        );

        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        music
            .Calls.Distinct()
            .Should()
            .BeEquivalentTo([
                LinkedChannelsDatabase.Twitch,
                LinkedChannelsDatabase.UnlinkedYouTube,
            ]);
    }

    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 1)]
    public async Task A_live_linked_channel_keeps_the_main_channels_player_polled_at_the_fast_rate(
        bool linkedIsLive,
        int polls
    )
    {
        MusicTestDbContext db = MusicTestDbContext.New();
        AddConnectedChannel(
            db,
            LinkedChannelsDatabase.Twitch,
            LinkedChannelsDatabase.Streamer,
            AuthEnums.Platform.Twitch
        );
        await db.SaveChangesAsync();
        ChannelContext offline = new()
        {
            BroadcasterId = LinkedChannelsDatabase.Twitch,
            TwitchChannelId = "123",
            ChannelName = "streamer",
        };
        ChannelContext linked = LinkedChannelsDatabase.YouTubeInMemory();
        linked.IsLive = linkedIsLive;
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.Get(LinkedChannelsDatabase.Twitch).Returns(offline);
        registry.GetAll().Returns([offline, linked]);
        FakeMusicService music = new();
        FakeTimeProvider clock = new(T0);
        MusicStatePollingService sut = new(
            new PollerScopeFactory(db, music, new RegisteredSpotifyStub()),
            new RecordingEventBus(),
            clock,
            registry,
            Substitute.For<IEngineFeed>(),
            new DetachedWork(NullLogger<DetachedWork>.Instance),
            NullLogger<MusicStatePollingService>.Instance
        );

        await sut.PollAllChannelsOnceAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(5));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        music.Calls.Should().HaveCount(polls);
    }

    private static void AddConnectedChannel(
        MusicTestDbContext db,
        Guid channelId,
        Guid ownerUserId,
        string provider
    )
    {
        string name = $"{provider}-{channelId:N}";
        db.Channels.Add(
            new()
            {
                Id = channelId,
                OwnerUserId = ownerUserId,
                Provider = provider,
                ExternalChannelId = name,
                Name = name,
                NameNormalized = name,
                OverlayToken = channelId.ToString("N"),
            }
        );
        db.IntegrationConnections.Add(
            new()
            {
                Id = Guid.NewGuid(),
                BroadcasterId = channelId,
                Provider = "spotify",
                Status = AuthEnums.IntegrationStatus.Connected,
                ProviderAccountId = name,
            }
        );
    }
}
