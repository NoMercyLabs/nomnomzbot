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
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Contracts.Music;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Infrastructure.Music;
using NSubstitute;

namespace NomNomzBot.Api.Tests.StreamerSettings;

/// <summary>
/// The music page belongs to the streamer: whichever linked channel is selected, it changes the block list and
/// the pinned buttons of the main channel.
/// </summary>
public sealed class LinkedChannelMusicPageTests : IAsyncLifetime
{
    private const string ButtonsKey = "music:player-buttons";

    private StreamerSettingsHost _host = null!;

    public async Task InitializeAsync() =>
        _host = await StreamerSettingsHost.StartAsync(RegisterMusic);

    public async Task DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task A_block_and_a_pinned_button_from_a_linked_channel_land_on_the_main_channel()
    {
        HttpResponseMessage block = await BlockAsync(
            StreamerSettingsHost.Owner,
            StreamerSettingsHost.YouTube
        );
        HttpResponseMessage pin = await PinAsync(
            StreamerSettingsHost.Owner,
            StreamerSettingsHost.Kick
        );

        block.StatusCode.Should().Be(HttpStatusCode.OK);
        pin.StatusCode.Should().Be(HttpStatusCode.OK);
        (await BlockedChannelsAsync()).Should().Equal(StreamerSettingsHost.Main);
        (await ButtonChannelsAsync()).Should().Equal(StreamerSettingsHost.Main);
        HttpResponseMessage list = await _host.SendAsync(
            StreamerSettingsHost.MainHelper,
            StreamerSettingsHost.Kick,
            HttpMethod.Get,
            "music/blocked-tracks"
        );
        (await list.Content.ReadAsStringAsync()).Should().Contain("spotify:track:blocked");
    }

    [Fact]
    public async Task A_stranger_and_a_helper_of_the_linked_channel_alone_change_nothing()
    {
        HttpResponseMessage helper = await BlockAsync(
            StreamerSettingsHost.LinkedHelper,
            StreamerSettingsHost.Kick
        );
        HttpResponseMessage stranger = await PinAsync(
            StreamerSettingsHost.Stranger,
            StreamerSettingsHost.Kick
        );

        helper.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        stranger.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await BlockedChannelsAsync()).Should().BeEmpty();
        (await ButtonChannelsAsync()).Should().BeEmpty();

        (await BlockAsync(StreamerSettingsHost.Stranger, StreamerSettingsHost.StrangerMain))
            .StatusCode.Should()
            .Be(HttpStatusCode.OK);
        (await BlockedChannelsAsync()).Should().Equal(StreamerSettingsHost.StrangerMain);
    }

    private Task<HttpResponseMessage> BlockAsync(Guid caller, Guid channel) =>
        _host.SendAsync(
            caller,
            channel,
            HttpMethod.Post,
            "music/blocked-tracks",
            new BlockTrackRequest("spotify", "spotify:track:blocked", "Blocked song")
        );

    private Task<HttpResponseMessage> PinAsync(Guid caller, Guid channel) =>
        _host.SendAsync(
            caller,
            channel,
            HttpMethod.Put,
            "music/player-buttons",
            new List<PlayerButtonDto>
            {
                new("", "Love", "heart", "music_save_track", new Dictionary<string, JsonElement>()),
            }
        );

    private Task<List<Guid>> BlockedChannelsAsync() =>
        _host.ReadAsync(db => db.BlockedTracks.Select(row => row.BroadcasterId).ToListAsync());

    private Task<List<Guid>> ButtonChannelsAsync() =>
        _host.ReadAsync(db =>
            db.Configurations.Where(row => row.Key == ButtonsKey)
                .Select(row => row.BroadcasterId!.Value)
                .ToListAsync()
        );

    // The block list and the pinned buttons are real; the players behind the page are the outside world.
    private static void RegisterMusic(IServiceCollection services)
    {
        services.AddScoped<IBlockedTrackService, BlockedTrackService>();
        services.AddScoped<IPlayerButtonService, PlayerButtonService>();
        services.AddSingleton(Substitute.For<IMusicService>());
        services.AddSingleton(Substitute.For<IMusicConfigService>());
        services.AddSingleton(Substitute.For<ISongRequestPageTokenService>());
        services.AddSingleton(Substitute.For<IMusicHistoryReader>());
        services.AddSingleton(Substitute.For<ISongRequestIntakeService>());
        services.AddSingleton(Substitute.For<IPlaybackStateReader>());
        services.AddSingleton(Substitute.For<IMusicProviderManageApi>());
    }
}
