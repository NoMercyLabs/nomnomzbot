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
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Commands.Builtins;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Commands.Builtins;

/// <summary>
/// <c>!points</c> and its alias <c>!balance</c> answer with the caller's REAL wallet balance in the channel's own
/// currency name (singular for one, plural otherwise), and stay silent when the channel's currency is off.
/// </summary>
public sealed class PointsBuiltinTests
{
    private readonly Guid _channel = Guid.CreateVersion7();
    private readonly Guid _viewer = Guid.CreateVersion7();
    private readonly ICurrencyAccountService _wallets = Substitute.For<ICurrencyAccountService>();
    private readonly ICurrencyConfigService _currencies = Substitute.For<ICurrencyConfigService>();
    private readonly IUserService _users = Substitute.For<IUserService>();

    private BuiltinCommandContext Context() =>
        new()
        {
            BroadcasterId = _channel,
            TriggeringUserId = "42",
            TriggeringUserDisplayName = "Stoney_Eagle",
            TriggeringUserLogin = "stoney_eagle",
            Personality = PersonalityTone.Informative,
        };

    private PointsBuiltin Builtin() =>
        new(_wallets, _currencies, _users, TestBuiltinComposer.Create());

    private void Seed(bool enabled, long balance)
    {
        _currencies
            .GetConfigAsync(_channel, Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new CurrencyConfigDto(
                        Guid.CreateVersion7(),
                        _channel,
                        "bean",
                        "beans",
                        null,
                        enabled,
                        0,
                        null,
                        0,
                        DateTime.UnixEpoch,
                        DateTime.UnixEpoch
                    )
                )
            );
        _users
            .GetOrCreateAsync(
                "42",
                "stoney_eagle",
                "Stoney_Eagle",
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new UserDto(
                        _viewer.ToString(),
                        "stoney_eagle",
                        "Stoney_Eagle",
                        null,
                        null,
                        DateTime.UnixEpoch,
                        DateTime.UnixEpoch
                    )
                )
            );
        _wallets
            .GetBalanceAsync(_channel, _viewer, Arg.Any<CancellationToken>())
            .Returns(Result.Success(balance));
    }

    [Fact]
    public async Task A_seeded_balance_is_spoken_in_the_plural_currency_name()
    {
        Seed(enabled: true, balance: 5400);

        Result<string> result = await Builtin().ExecuteAsync(Context());

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("Stoney_Eagle has 5400 beans.");
    }

    [Fact]
    public async Task A_balance_of_one_uses_the_singular_currency_name()
    {
        Seed(enabled: true, balance: 1);

        Result<string> result = await Builtin().ExecuteAsync(Context());

        result.Value.Should().Be("Stoney_Eagle has 1 bean.");
    }

    [Fact]
    public async Task The_balance_alias_speaks_the_same_line_as_points()
    {
        Seed(enabled: true, balance: 12);
        BalanceBuiltin alias = new(_wallets, _currencies, _users, TestBuiltinComposer.Create());

        Result<string> result = await alias.ExecuteAsync(Context());

        alias.BuiltinKey.Should().Be("balance");
        result.Value.Should().Be("Stoney_Eagle has 12 beans.");
    }

    [Fact]
    public async Task A_disabled_currency_stays_silent_and_never_reads_the_wallet()
    {
        Seed(enabled: false, balance: 5400);

        Result<string> result = await Builtin().ExecuteAsync(Context());

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
        await _wallets.DidNotReceiveWithAnyArgs().GetBalanceAsync(default, default, default);
    }

    [Fact]
    public void Both_triggers_share_the_points_reply_group_and_feature_area()
    {
        Builtin().FeatureArea.Should().Be(BuiltinFeatureAreas.Points);
        BuiltinResponseSlots.ReplyGroupFor("balance").Should().Be("points");
        BuiltinResponseSlots.ReplyGroupFor("points").Should().Be("points");
    }
}
