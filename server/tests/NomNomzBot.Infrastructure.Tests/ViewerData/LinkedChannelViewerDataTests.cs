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
using NomNomzBot.Application.ViewerData.Dtos;
using NomNomzBot.Domain.ViewerData.Entities;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform;
using NomNomzBot.Infrastructure.ViewerData;

namespace NomNomzBot.Infrastructure.Tests.ViewerData;

/// <summary>
/// A streamer has one set of saved viewer data. A linked chat writes to the main channel, and a value it saved
/// before that stays readable until the main channel has its own.
/// </summary>
public sealed class LinkedChannelViewerDataTests : IDisposable
{
    private static readonly Guid Viewer = Guid.Parse("0199c000-0000-7000-8000-0000000000e1");

    private readonly LinkedChannelsDatabase _database = new();

    public LinkedChannelViewerDataTests()
    {
        using AppDbContext db = _database.NewContext();
        db.Users.Add(
            new()
            {
                Id = Viewer,
                TwitchUserId = "1001",
                Username = "viewer",
                UsernameNormalized = "viewer",
                DisplayName = "Viewer",
            }
        );
        db.SaveChanges();
    }

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task A_value_set_in_a_linked_chat_is_saved_on_the_main_channel_and_read_in_both()
    {
        await using AppDbContext linked = _database.NewRequestContext(
            LinkedChannelsDatabase.YouTube
        );
        await using AppDbContext main = _database.NewRequestContext(LinkedChannelsDatabase.Twitch);

        Result set = await Data(linked)
            .SetAsync(LinkedChannelsDatabase.YouTube, Viewer, "game", "Peak");

        set.IsSuccess.Should().BeTrue(set.ErrorMessage);
        (await LiveAsync()).Should().Equal((LinkedChannelsDatabase.Twitch, "Peak"));
        (await Data(linked).GetAsync(LinkedChannelsDatabase.YouTube, Viewer, "game"))
            .Value.Should()
            .Be("Peak");
        (await Data(main).GetAsync(LinkedChannelsDatabase.Twitch, Viewer, "game"))
            .Value.Should()
            .Be("Peak");
    }

    [Fact]
    public async Task A_number_left_on_a_linked_chat_is_counted_on_from_once_and_never_added_up()
    {
        await SaveAsync(LinkedChannelsDatabase.YouTube, "5");
        await using AppDbContext db = _database.NewRequestContext(LinkedChannelsDatabase.YouTube);
        ViewerDataService data = Data(db);

        Result<long> first = await data.AdjustAsync(
            LinkedChannelsDatabase.YouTube,
            Viewer,
            "game",
            2
        );
        Result<long> second = await data.AdjustAsync(
            LinkedChannelsDatabase.Twitch,
            Viewer,
            "game",
            2
        );

        first.Value.Should().Be(7);
        second.Value.Should().Be(9);
        (await data.GetAsync(LinkedChannelsDatabase.YouTube, Viewer, "game"))
            .Value.Should()
            .Be("9");
        Result<PagedList<ViewerDataKeySummary>> keys = await data.ListKeysAsync(
            LinkedChannelsDatabase.YouTube,
            search: null,
            new()
        );
        keys.Value.Items.Should().Equal(new ViewerDataKeySummary("game", 1));
    }

    [Fact]
    public async Task A_deleted_value_does_not_come_back_from_a_linked_chat()
    {
        await SaveAsync(LinkedChannelsDatabase.Twitch, "main");
        await SaveAsync(LinkedChannelsDatabase.YouTube, "linked");
        await SaveAsync(LinkedChannelsDatabase.UnlinkedYouTube, "of a stranger");
        await using AppDbContext db = _database.NewRequestContext(LinkedChannelsDatabase.Twitch);

        Result deleted = await Data(db).DeleteAsync(LinkedChannelsDatabase.Twitch, Viewer, "game");

        deleted.IsSuccess.Should().BeTrue(deleted.ErrorMessage);
        (await LiveAsync())
            .Should()
            .Equal((LinkedChannelsDatabase.UnlinkedYouTube, "of a stranger"));
    }

    [Fact]
    public async Task A_clear_from_a_linked_chat_empties_the_key_for_the_streamer_and_not_for_a_stranger()
    {
        await SaveAsync(LinkedChannelsDatabase.Twitch, "main");
        await SaveAsync(LinkedChannelsDatabase.YouTube, "linked");
        await SaveAsync(LinkedChannelsDatabase.UnlinkedYouTube, "of a stranger");
        await using AppDbContext db = _database.NewRequestContext(LinkedChannelsDatabase.YouTube);

        Result<int> cleared = await Data(db)
            .ClearKeyForAllAsync(LinkedChannelsDatabase.YouTube, "game");

        cleared.Value.Should().Be(1);
        (await LiveAsync())
            .Should()
            .Equal((LinkedChannelsDatabase.UnlinkedYouTube, "of a stranger"));
    }

    private static ViewerDataService Data(AppDbContext db) => new(db, TimeProvider.System);

    private async Task SaveAsync(Guid channelId, string value)
    {
        await using AppDbContext db = _database.NewContext();
        db.ViewerData.Add(
            new()
            {
                BroadcasterId = channelId,
                ViewerUserId = Viewer,
                Key = "game",
                Value = value,
            }
        );
        await db.SaveChangesAsync();
    }

    private async Task<List<(Guid Channel, string Value)>> LiveAsync()
    {
        await using AppDbContext db = _database.NewContext();
        List<ViewerDatum> rows = await db.ViewerData.AsNoTracking().ToListAsync();
        return [.. rows.Select(row => (row.BroadcasterId, row.Value))];
    }
}
