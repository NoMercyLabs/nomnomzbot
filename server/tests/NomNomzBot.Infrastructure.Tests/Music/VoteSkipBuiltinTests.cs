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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Infrastructure.Commands.Builtins;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Tests.Commands.Builtins;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Music;

/// <summary>Proves !voteskip: distinct viewers reach the threshold once, a repeat vote never counts.</summary>
public sealed class VoteSkipBuiltinTests
{
    private static readonly Guid Broadcaster = Guid.Parse("0192a000-0000-7000-8000-0000000ac003");

    private static BuiltinCommandContext Ctx(string userId) =>
        new()
        {
            BroadcasterId = Broadcaster,
            TriggeringUserId = userId,
            TriggeringUserDisplayName = userId,
            TriggeringUserLogin = userId,
            Args = string.Empty,
        };

    private static NowPlaying Playing(string uri) =>
        new(
            TrackName: "Song",
            Artist: "Artist",
            Album: null,
            ImageUrl: null,
            DurationMs: 180_000,
            ProgressMs: 1_000,
            IsPlaying: true,
            Volume: 50,
            RequestedBy: null,
            Provider: "spotify",
            TrackUri: uri
        );

    private static (VoteSkipBuiltin Sut, IMusicService Music) Build(string uri)
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetNowPlayingAsync(Broadcaster.ToString(), Arg.Any<CancellationToken>())
            .Returns(Playing(uri));
        music
            .SkipAsync(
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        return (
            new VoteSkipBuiltin(music, TestBuiltinComposer.Create(), new VoteSkipTallies()),
            music
        );
    }

    [Fact]
    public async Task Three_distinct_users_skip_once_and_a_repeat_vote_does_not_count()
    {
        (VoteSkipBuiltin sut, IMusicService music) = Build("spotify:track:one");

        Result<string> first = await sut.ExecuteAsync(Ctx("u1"));
        Result<string> repeat = await sut.ExecuteAsync(Ctx("u1"));
        Result<string> second = await sut.ExecuteAsync(Ctx("u2"));

        first.Value.Should().Contain("1/3");
        repeat.Value.Should().NotContain("2/3");
        second.Value.Should().Contain("2/3");
        await music.DidNotReceiveWithAnyArgs().SkipAsync(default!, default, default, default);

        Result<string> third = await sut.ExecuteAsync(Ctx("u3"));

        third.Value.Should().Contain("3");
        await music
            .Received(1)
            .SkipAsync(
                Broadcaster.ToString(),
                "u3",
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Votes_restart_after_a_skip()
    {
        (VoteSkipBuiltin sut, IMusicService music) = Build("spotify:track:one");
        foreach (string user in new[] { "u1", "u2", "u3" })
            await sut.ExecuteAsync(Ctx(user));

        Result<string> next = await sut.ExecuteAsync(Ctx("u1"));

        next.Value.Should().Contain("1/3");
        await music
            .Received(1)
            .SkipAsync(
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public void The_builtin_is_open_to_everyone_in_the_music_area()
    {
        (VoteSkipBuiltin sut, _) = Build("spotify:track:one");

        sut.BuiltinKey.Should().Be("voteskip");
        sut.DefaultMinPermissionLevel.Should().Be(0);
        sut.FeatureArea.Should().Be(BuiltinFeatureAreas.MusicPlayback);
    }
}
