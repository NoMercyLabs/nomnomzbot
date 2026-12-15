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
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Commands.Builtins;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Commands.Builtins;

public sealed class SongHistoryBuiltinTests
{
    private static readonly Guid Broadcaster = Guid.Parse("0192a000-0000-7000-8000-000000009932");

    private static BuiltinCommandContext Context() =>
        new()
        {
            BroadcasterId = Broadcaster,
            TriggeringUserId = "twitch-lurker",
            TriggeringUserDisplayName = "Lurker",
            TriggeringUserLogin = "lurker",
            Args = "",
            Personality = PersonalityTone.Informative,
        };

    private static SongHistoryItemDto Item(string name, string artist) =>
        new(name, artist, null, "spotify", "1", "Viewer", DateTime.UtcNow);

    private static SongHistoryBuiltin Sut(List<SongHistoryItemDto> items)
    {
        IMusicHistoryReader reader = Substitute.For<IMusicHistoryReader>();
        reader
            .GetRecentAsync(Broadcaster, 5, Arg.Any<CancellationToken>())
            .Returns(Result.Success(items));
        return new SongHistoryBuiltin(reader, TestBuiltinComposer.Create());
    }

    [Fact]
    public async Task The_reply_lists_the_tracks_in_the_order_the_reader_gave_them()
    {
        Result<string> result = await Sut([Item("Newest", "A"), Item("Older", "B")])
            .ExecuteAsync(Context());

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("Last 2 requested: Newest - A | Older - B");
    }

    [Fact]
    public async Task An_empty_history_gets_its_own_reply()
    {
        Result<string> result = await Sut([]).ExecuteAsync(Context());

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("No songs were requested yet.");
    }

    [Fact]
    public void The_builtin_is_in_the_music_area_with_a_30_second_cooldown()
    {
        SongHistoryBuiltin sut = Sut([]);

        sut.BuiltinKey.Should().Be("songhistory");
        sut.FeatureArea.Should().Be(BuiltinFeatureAreas.MusicPlayback);
        sut.DefaultCooldownSeconds.Should().Be(30);
        sut.DefaultMinPermissionLevel.Should().Be(0);
    }
}
