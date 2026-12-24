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
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Infrastructure.Commands.Builtins;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Commands.Builtins;

/// <summary>
/// <c>!leaderboard</c> (legacy parity, S068d) proves the reply is built from the REAL ranked entries
/// returned by <see cref="IEconomyLeaderboardService.GetRankingAsync"/> — seeded fake entries must show up
/// verbatim in the rendered text, not a hardcoded string — and that a channel with no configured leaderboard
/// gets a truthful "none configured" reply instead of fabricated data.
/// </summary>
public sealed class LeaderboardBuiltinTests
{
    private static readonly Guid Broadcaster = Guid.Parse("0192a000-0000-7000-8000-00000000a501");
    private static readonly Guid ConfigId = Guid.Parse("0192a000-0000-7000-8000-00000000a502");

    private static BuiltinCommandContext Context() =>
        new()
        {
            BroadcasterId = Broadcaster,
            TriggeringUserId = "viewer-1",
            TriggeringUserDisplayName = "Viewer",
        };

    private static LeaderboardConfigDto Config(bool isPublic, string metric = "points") =>
        new(
            ConfigId,
            Broadcaster,
            JarId: null,
            Metric: metric,
            Scope: "channel",
            Period: "alltime",
            IsPublic: isPublic,
            TopN: 5,
            CreatedAt: DateTime.UtcNow,
            UpdatedAt: DateTime.UtcNow
        );

    [Fact]
    public async Task Reply_contains_the_real_queried_ranking_entries_not_a_hardcoded_string()
    {
        IEconomyLeaderboardService leaderboards = Substitute.For<IEconomyLeaderboardService>();
        leaderboards
            .ListConfigsAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<LeaderboardConfigDto>>([Config(isPublic: true)]));

        List<LeaderboardEntryDto> entries =
        [
            new(1, Guid.NewGuid(), Guid.NewGuid(), "TopFan", 900),
            new(2, Guid.NewGuid(), Guid.NewGuid(), "SecondPlace", 650),
            new(3, Guid.NewGuid(), Guid.NewGuid(), "ThirdWheel", 400),
        ];
        leaderboards
            .GetRankingAsync(Broadcaster, ConfigId, 5, Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<LeaderboardEntryDto>>(entries));

        LeaderboardBuiltin sut = new(
            leaderboards,
            Substitute.For<ICurrencyConfigService>(),
            new BuiltinResponseComposer(
                TestTemplateResolver.Create(),
                NoPlatformBuiltinReplies.Instance,
                FakeChannelBuiltinReplies.None
            )
        );

        Result<string> result = await sut.ExecuteAsync(Context());

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Contain("TopFan").And.Contain("900");
        result.Value.Should().Contain("SecondPlace").And.Contain("650");
        result.Value.Should().Contain("ThirdWheel").And.Contain("400");
        result.Value.Should().Contain("points");
    }

    [Fact]
    public async Task No_configured_leaderboard_reports_truthfully_instead_of_fabricating_rankings()
    {
        IEconomyLeaderboardService leaderboards = Substitute.For<IEconomyLeaderboardService>();
        leaderboards
            .ListConfigsAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<LeaderboardConfigDto>>([]));

        LeaderboardBuiltin sut = new(
            leaderboards,
            Substitute.For<ICurrencyConfigService>(),
            new BuiltinResponseComposer(
                TestTemplateResolver.Create(),
                NoPlatformBuiltinReplies.Instance,
                FakeChannelBuiltinReplies.None
            )
        );

        Result<string> result = await sut.ExecuteAsync(Context());

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Contain("No leaderboard is configured");

        await leaderboards
            .DidNotReceive()
            .GetRankingAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<int?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_channel_with_only_private_boards_gets_the_no_leaderboard_reply()
    {
        IEconomyLeaderboardService leaderboards = LeaderboardWith(
            [new(1, Guid.NewGuid(), Guid.NewGuid(), "SecretSaver", 900)],
            isPublic: false
        );

        Result<string> result = await new LeaderboardBuiltin(
            leaderboards,
            Substitute.For<ICurrencyConfigService>(),
            TestBuiltinComposer.Create()
        ).ExecuteAsync(Context());

        result.Value.Should().Contain("No leaderboard is configured");
        result.Value.Should().NotContain("SecretSaver").And.NotContain("900");
    }

    [Fact]
    public async Task A_channel_override_of_the_top_slot_rewords_the_ranking_reply_only()
    {
        FakeChannelBuiltinReplies replies = new FakeChannelBuiltinReplies().Set(
            Broadcaster,
            BuiltinResponseSlots.Leaderboard.Key,
            BuiltinResponseSlots.Leaderboard.Top,
            "Hall of fame ({leaderboard.count}): {leaderboard.list}"
        );
        IEconomyLeaderboardService withRanking = LeaderboardWith([
            new(1, Guid.NewGuid(), Guid.NewGuid(), "TopFan", 900),
        ]);
        IEconomyLeaderboardService withoutConfig = Substitute.For<IEconomyLeaderboardService>();
        withoutConfig
            .ListConfigsAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<LeaderboardConfigDto>>([]));

        Result<string> top = await new LeaderboardBuiltin(
            withRanking,
            Substitute.For<ICurrencyConfigService>(),
            TestBuiltinComposer.Create(replies)
        ).ExecuteAsync(Context());
        Result<string> none = await new LeaderboardBuiltin(
            withoutConfig,
            Substitute.For<ICurrencyConfigService>(),
            TestBuiltinComposer.Create(replies)
        ).ExecuteAsync(Context());

        top.Value.Should().Be("Hall of fame (1): #1 TopFan (900)");
        none.Value.Should().Be("No leaderboard is configured for this channel yet.");
    }

    [Fact]
    public async Task A_channel_override_of_the_empty_slot_rewords_the_no_entries_reply()
    {
        FakeChannelBuiltinReplies replies = new FakeChannelBuiltinReplies().Set(
            Broadcaster,
            BuiltinResponseSlots.Leaderboard.Key,
            BuiltinResponseSlots.Leaderboard.Empty,
            "Nobody yet - be the first!"
        );

        Result<string> result = await new LeaderboardBuiltin(
            LeaderboardWith([]),
            Substitute.For<ICurrencyConfigService>(),
            TestBuiltinComposer.Create(replies)
        ).ExecuteAsync(Context());

        result.Value.Should().Be("Nobody yet - be the first!");
    }

    [Fact]
    public async Task A_balance_board_names_the_currency_singular_for_one_and_plural_otherwise()
    {
        ICurrencyConfigService currencies = CurrencyNamed("Acorn", "Acorns");
        IEconomyLeaderboardService board = LeaderboardWith(
            [
                new(1, Guid.NewGuid(), Guid.NewGuid(), "Squirrel", 120),
                new(2, Guid.NewGuid(), Guid.NewGuid(), "Chipmunk", 1),
            ],
            metric: "balance"
        );

        Result<string> result = await new LeaderboardBuiltin(
            board,
            currencies,
            TestBuiltinComposer.Create()
        ).ExecuteAsync(Context());

        result.Value.Should().Contain("#1 Squirrel (120 Acorns)");
        result.Value.Should().Contain("#2 Chipmunk (1 Acorn)");
        result.Value.Should().Contain("Acorns");
    }

    [Fact]
    public async Task A_balance_board_exposes_the_currency_variable_to_a_channel_override()
    {
        FakeChannelBuiltinReplies replies = new FakeChannelBuiltinReplies().Set(
            Broadcaster,
            BuiltinResponseSlots.Leaderboard.Key,
            BuiltinResponseSlots.Leaderboard.Top,
            "Richest in {leaderboard.currency}: {leaderboard.list}"
        );

        Result<string> result = await new LeaderboardBuiltin(
            LeaderboardWith([new(1, Guid.NewGuid(), Guid.NewGuid(), "Squirrel", 5)], "balance"),
            CurrencyNamed("Acorn", "Acorns"),
            TestBuiltinComposer.Create(replies)
        ).ExecuteAsync(Context());

        result.Value.Should().Be("Richest in Acorns: #1 Squirrel (5 Acorns)");
    }

    [Fact]
    public async Task A_non_currency_board_keeps_plain_values_and_never_reads_the_currency()
    {
        ICurrencyConfigService currencies = Substitute.For<ICurrencyConfigService>();

        Result<string> result = await new LeaderboardBuiltin(
            LeaderboardWith([new(1, Guid.NewGuid(), Guid.NewGuid(), "TopFan", 900)]),
            currencies,
            TestBuiltinComposer.Create()
        ).ExecuteAsync(Context());

        result.Value.Should().Be("Top points: #1 TopFan (900)");
        await currencies
            .DidNotReceive()
            .GetConfigAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    private static ICurrencyConfigService CurrencyNamed(string singular, string plural)
    {
        ICurrencyConfigService currencies = Substitute.For<ICurrencyConfigService>();
        currencies
            .GetConfigAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new CurrencyConfigDto(
                        Guid.NewGuid(),
                        Broadcaster,
                        singular,
                        plural,
                        IconUrl: null,
                        IsEnabled: true,
                        StartingBalance: 0,
                        MaxBalance: null,
                        DecimalPlaces: 0,
                        CreatedAt: DateTime.UtcNow,
                        UpdatedAt: DateTime.UtcNow
                    )
                )
            );
        return currencies;
    }

    private static IEconomyLeaderboardService LeaderboardWith(
        List<LeaderboardEntryDto> entries,
        string metric = "points",
        bool isPublic = true
    )
    {
        IEconomyLeaderboardService leaderboards = Substitute.For<IEconomyLeaderboardService>();
        leaderboards
            .ListConfigsAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(
                Result.Success<IReadOnlyList<LeaderboardConfigDto>>([Config(isPublic, metric)])
            );
        leaderboards
            .GetRankingAsync(Broadcaster, ConfigId, 5, Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<LeaderboardEntryDto>>(entries));
        return leaderboards;
    }
}
