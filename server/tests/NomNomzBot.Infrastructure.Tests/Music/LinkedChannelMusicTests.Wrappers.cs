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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Music;

public sealed partial class LinkedChannelMusicTests
{
    [Theory]
    [MemberData(nameof(ChatAndMusicChannel))]
    public async Task Closing_requests_closes_them_on_the_main_channel_only(Guid chat, Guid owner)
    {
        await using AppDbContext db = _database.NewContext();
        IEventBus events = Substitute.For<IEventBus>();
        _music.SnapshotQueue(Arg.Any<string>()).Returns([]);
        MainChannelSongRequestIntakeService sut = new(
            new SongRequestIntakeService(_config.Service, _music, events),
            MainChannelOver(db)
        );

        Result<bool> changed = await sut.SetRequestsOpenAsync(chat.ToString(), open: false);

        changed.Value.Should().BeTrue();
        (await RequestsOpenOn(owner)).Should().BeFalse();
        Guid other = (owner == LinkedChannelsDatabase.Twitch) switch
        {
            true => LinkedChannelsDatabase.UnlinkedYouTube,
            false => LinkedChannelsDatabase.Twitch,
        };
        (await RequestsOpenOn(other)).Should().BeTrue();
        events
            .ReceivedCalls()
            .SelectMany(call => call.GetArguments())
            .OfType<SongRequestQueueChangedEvent>()
            .Should()
            .ContainSingle()
            .Which.BroadcasterId.Should()
            .Be(owner);
    }

    [Theory]
    [MemberData(nameof(ChatAndMusicChannel))]
    public async Task The_settings_of_a_chat_are_the_settings_of_the_main_channel(
        Guid chat,
        Guid owner
    )
    {
        await using AppDbContext db = _database.NewContext();
        MainChannelMusicConfigService sut = new(_config.Service, MainChannelOver(db));

        await sut.UpdateConfigAsync(chat.ToString(), new UpdateMusicConfigDto { MaxQueueSize = 7 });
        Result<MusicConfigDto> read = await sut.GetConfigAsync(chat.ToString());

        read.Value.MaxQueueSize.Should().Be(7);
        (await _config.Service.GetConfigAsync(owner.ToString())).Value.MaxQueueSize.Should().Be(7);
    }

    [Theory]
    [MemberData(nameof(ChatAndMusicChannel))]
    public async Task The_song_history_of_a_chat_is_the_history_of_the_main_channel(
        Guid chat,
        Guid owner
    )
    {
        await using AppDbContext db = _database.NewContext();
        AddRequest(db, LinkedChannelsDatabase.Twitch, "Main Favorite");
        AddRequest(db, LinkedChannelsDatabase.UnlinkedYouTube, "Own Favorite");
        await db.SaveChangesAsync();
        MainChannelMusicHistoryReader sut = new(new MusicHistoryReader(db), MainChannelOver(db));

        Result<List<SongHistoryItemDto>> recent = await sut.GetRecentAsync(chat, 10);

        recent
            .Value.Select(song => song.TrackName)
            .Should()
            .Equal(owner == LinkedChannelsDatabase.Twitch ? "Main Favorite" : "Own Favorite");
    }

    private static MainChannel MainChannelOver(AppDbContext db) =>
        new(db, Substitute.For<IChannelRegistry>(), new CurrentTenantService());

    private async Task<bool> RequestsOpenOn(Guid channel) =>
        (await _config.Service.GetConfigAsync(channel.ToString())).Value.RequestsOpen;
}
