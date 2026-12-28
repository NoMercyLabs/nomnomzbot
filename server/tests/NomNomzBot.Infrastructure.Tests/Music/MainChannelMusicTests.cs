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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Domain.Music.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Music;

/// <summary>Music is one per streamer: what a linked channel asks for happens on the main channel.</summary>
public sealed class MainChannelMusicTests : IDisposable
{
    private const string TrackUri = "spotify:track:4uLU6hMCjMI75M1A2tKUQC";
    private static readonly BlockTrackRequest Song = new("spotify", TrackUri, "Example Song");

    private readonly LinkedChannelsDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task A_song_banned_from_a_linked_channel_is_banned_on_the_main_channel()
    {
        CurrentTenantService tenant = new();
        tenant.SetTenant(LinkedChannelsDatabase.YouTube);
        await using AppDbContext request = _database.NewRequestContext(tenant);
        MainChannelBlockedTrackService sut = Build(request, tenant);

        Result<BlockedTrackDto> banned = await sut.BlockAsync(LinkedChannelsDatabase.YouTube, Song);

        banned.IsSuccess.Should().BeTrue();
        (await ChannelsWithTheBanAsync()).Should().Equal(LinkedChannelsDatabase.Twitch);
        (await sut.IsBlockedAsync(LinkedChannelsDatabase.YouTube, TrackUri)).Should().BeTrue();
        tenant.BroadcasterId.Should().Be(LinkedChannelsDatabase.YouTube);
    }

    [Fact]
    public async Task A_channel_of_another_streamer_keeps_its_own_songs()
    {
        await using AppDbContext db = _database.NewContext();
        MainChannelBlockedTrackService sut = Build(db, new());

        await sut.BlockAsync(LinkedChannelsDatabase.UnlinkedYouTube, Song);

        (await ChannelsWithTheBanAsync()).Should().Equal(LinkedChannelsDatabase.UnlinkedYouTube);
        (await sut.IsBlockedAsync(LinkedChannelsDatabase.YouTube, TrackUri)).Should().BeFalse();
    }

    private static MainChannelBlockedTrackService Build(
        AppDbContext db,
        CurrentTenantService tenant
    ) =>
        new(
            new BlockedTrackService(db),
            new MainChannel(db, Substitute.For<IChannelRegistry>(), tenant)
        );

    private async Task<List<Guid>> ChannelsWithTheBanAsync()
    {
        await using AppDbContext db = _database.NewContext();
        return await db.Set<BlockedTrack>()
            .Select(blockedTrack => blockedTrack.BroadcasterId)
            .ToListAsync();
    }
}
