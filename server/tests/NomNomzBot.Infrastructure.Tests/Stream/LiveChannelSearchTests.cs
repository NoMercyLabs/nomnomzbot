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
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Raids;
using NomNomzBot.Infrastructure.Stream;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Stream;

/// <summary>The live channels a raid can go to: what is asked of Twitch, and in which order they come back.</summary>
public sealed class LiveChannelSearchTests
{
    private readonly ITwitchSearchApi _search = Substitute.For<ITwitchSearchApi>();
    private readonly ITwitchStreamsApi _streams = Substitute.For<ITwitchStreamsApi>();
    private TwitchStreamsFilter? _asked;

    [Fact]
    public async Task The_best_name_match_comes_first_and_then_the_most_watched()
    {
        Finds(
            Hit("1", "akanister"),
            Hit("2", "kanida"),
            Hit("3", "kani_dev"),
            Hit("4", "kani"),
            Hit("5", "other")
        );
        Live(
            Stream("1", "akanister", 900),
            Stream("2", "kanida", 5),
            Stream("3", "kani_dev", 40),
            Stream("4", "kani", 1),
            Stream("5", "other", 9000)
        );

        IReadOnlyList<LiveChannel> found = await FindAsync("@Kani");

        found
            .Select(channel => (channel.Login, channel.ViewerCount))
            .Should()
            .Equal(
                ("kani", 1),
                ("kani_dev", 40),
                ("kanida", 5),
                ("akanister", 900),
                ("other", 9000)
            );
        found[1]
            .Should()
            .Be(new LiveChannel("3", "KANI_DEV", "kani_dev", "https://img/kani_dev", "Art", 40));
    }

    [Fact]
    public async Task A_live_channel_the_search_missed_is_found_by_its_login()
    {
        Finds();
        Live(Stream("3", "kani_dev", 12));

        IReadOnlyList<LiveChannel> found = await FindAsync("kani_dev");

        found.Should().Equal(new LiveChannel("3", "KANI_DEV", "kani_dev", null, "Art", 12));
    }

    [Fact]
    public async Task A_word_that_cannot_be_a_login_is_not_read_as_one()
    {
        Finds(Hit("3", "kani_dev"));
        Live();

        await FindAsync("kani dev");

        _asked!.UserLogins.Should().Equal("kani_dev");
    }

    [Fact]
    public async Task Without_the_viewer_counts_the_names_still_come_back()
    {
        Finds(Hit("3", "kani_dev"));
        _streams
            .GetStreamsAsync(
                Arg.Any<TwitchStreamsFilter>(),
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<TwitchPage<TwitchStream>>("down", "TWITCH_UNAVAILABLE"));

        LiveChannel only = (await FindAsync("kani")).Should().ContainSingle().Subject;

        only.Login.Should().Be("kani_dev");
        only.ViewerCount.Should().BeNull();
    }

    [Fact]
    public async Task A_hit_without_a_start_time_counts_only_when_its_stream_is_live()
    {
        Finds(
            Hit("1", "kani_ended") with
            {
                StartedAt = null,
            },
            Hit("2", "kani_back") with
            {
                StartedAt = null,
            }
        );
        Live(Stream("2", "kani_back", 7));

        IReadOnlyList<LiveChannel> found = await FindAsync("kani");

        found
            .Should()
            .Equal(
                new LiveChannel("2", "KANI_BACK", "kani_back", "https://img/kani_back", "Art", 7)
            );
    }

    [Fact]
    public async Task A_failed_search_is_a_failure_and_not_an_empty_list()
    {
        _search
            .SearchChannelsAsync(
                "kani",
                true,
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<TwitchPage<TwitchSearchChannel>>("down", "TWITCH_UNAVAILABLE"));

        Result<IReadOnlyList<LiveChannel>> found = await new LiveChannelSearch(
            _search,
            _streams
        ).FindAsync("kani");

        found.ErrorCode.Should().Be("TWITCH_UNAVAILABLE");
    }

    private async Task<IReadOnlyList<LiveChannel>> FindAsync(string query) =>
        (await new LiveChannelSearch(_search, _streams).FindAsync(query)).Value;

    // Answers only a search for live channels.
    private void Finds(params TwitchSearchChannel[] hits) =>
        _search
            .SearchChannelsAsync(
                Arg.Any<string>(),
                true,
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new TwitchPage<TwitchSearchChannel>(hits, null, hits.Length)));

    private void Live(params TwitchStream[] streams) =>
        _streams
            .GetStreamsAsync(
                Arg.Do<TwitchStreamsFilter>(filter => _asked = filter),
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new TwitchPage<TwitchStream>(streams, null, streams.Length)));

    private static TwitchSearchChannel Hit(string id, string login) =>
        new(
            id,
            login,
            login.ToUpperInvariant(),
            "en",
            "",
            "Art",
            true,
            [],
            [],
            $"https://img/{login}",
            "",
            DateTimeOffset.UnixEpoch
        );

    private static TwitchStream Stream(string id, string login, int viewers) =>
        new(
            $"s{id}",
            id,
            login,
            login.ToUpperInvariant(),
            "",
            "Art",
            "live",
            "",
            [],
            viewers,
            default,
            "en",
            "",
            false
        );
}
