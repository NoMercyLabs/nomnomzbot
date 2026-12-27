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
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Commands.Builtins;
using NomNomzBot.Infrastructure.Commands.FeatureAreas;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Commands.Builtins;

/// <summary>
/// <c>!leaderboard</c> belongs to the points area: with no leaderboard set up on the channel it stays silent and
/// unlisted, and it answers once one exists.
/// </summary>
public sealed class LeaderboardBuiltinFeatureGateTests
{
    private static readonly Guid Channel = Guid.Parse("0198a000-0000-7000-8000-00000000f003");

    [Fact]
    public async Task The_leaderboard_is_inactive_when_the_channel_has_no_leaderboard()
    {
        (LeaderboardBuiltin builtin, IBuiltinFeatureGate gate) = Build([]);

        FeatureAreaStatus status = await gate.CheckAsync(builtin, Channel);

        status.IsActive.Should().BeFalse();
        status.Reason.Should().Be("No leaderboard is set up.");
    }

    [Fact]
    public async Task The_leaderboard_is_active_when_the_channel_has_one()
    {
        (LeaderboardBuiltin builtin, IBuiltinFeatureGate gate) = Build([Config()]);

        FeatureAreaStatus status = await gate.CheckAsync(builtin, Channel);

        status.IsActive.Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_balance_commands_follow_the_currency_not_the_leaderboards(bool enabled)
    {
        ICurrencyConfigService currencies = Substitute.For<ICurrencyConfigService>();
        currencies
            .GetConfigAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(Result.Success(Currency(enabled)));
        IEconomyLeaderboardService leaderboards = Substitute.For<IEconomyLeaderboardService>();
        leaderboards
            .ListConfigsAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<LeaderboardConfigDto>>([]));
        PointsFeatureProbe probe = new(leaderboards, currencies);

        FeatureAreaStatus points = await probe.ProbeAsync(Channel, "points");
        FeatureAreaStatus balance = await probe.ProbeAsync(Channel, "balance");

        points.IsActive.Should().Be(enabled);
        balance.IsActive.Should().Be(enabled);
    }

    private static CurrencyConfigDto Currency(bool enabled) =>
        new(
            Guid.Parse("0198a000-0000-7000-8000-00000000f203"),
            Channel,
            "bean",
            "beans",
            null,
            enabled,
            0,
            null,
            0,
            DateTime.UnixEpoch,
            DateTime.UnixEpoch
        );

    private static (LeaderboardBuiltin Builtin, IBuiltinFeatureGate Gate) Build(
        IReadOnlyList<LeaderboardConfigDto> configs
    )
    {
        IEconomyLeaderboardService leaderboards = Substitute.For<IEconomyLeaderboardService>();
        leaderboards
            .ListConfigsAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(Result.Success(configs));
        LeaderboardBuiltin builtin = new(
            leaderboards,
            Substitute.For<ICurrencyConfigService>(),
            TestBuiltinComposer.Create()
        );
        BuiltinFeatureGate gate = new(
            [new PointsFeatureProbe(leaderboards, Substitute.For<ICurrencyConfigService>())],
            NullLogger<BuiltinFeatureGate>.Instance
        );
        return (builtin, gate);
    }

    private static LeaderboardConfigDto Config() =>
        new(
            Guid.Parse("0198a000-0000-7000-8000-00000000f103"),
            Channel,
            null,
            "points",
            "channel",
            "all_time",
            true,
            5,
            DateTime.UnixEpoch,
            DateTime.UnixEpoch
        );
}
