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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Infrastructure.Platform.RateLimiting;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// The cooldown reply states the real time left, read from the cooldown manager's stored expiry on a fake clock,
/// rounded up and worded as seconds or m:ss.
/// </summary>
public sealed class CooldownRemainingTextTests
{
    private const string Channel = "channel-1";
    private const string Command = "hug";

    [Theory]
    [InlineData(1, "1s")]
    [InlineData(59, "59s")]
    [InlineData(125, "2:05")]
    public void The_remaining_text_matches_the_stored_expiry(int cooldownSeconds, string expected)
    {
        FakeTimeProvider clock = new(new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero));
        CooldownManager cooldowns = new(clock);
        cooldowns.SetCooldown(Channel, Command, TimeSpan.FromSeconds(cooldownSeconds));

        TimeSpan remaining = cooldowns.GetRemainingCooldown(Channel, Command)!.Value;

        IReadOnlyDictionary<string, string> variables = CooldownRemainingText.Variables(
            "?",
            Command,
            remaining
        );
        variables["prefix"].Should().Be("?");
        variables["remaining"].Should().Be(expected);
        variables["command"].Should().Be(Command);
    }

    [Fact]
    public void A_part_second_left_rounds_up_and_time_passing_shrinks_the_text()
    {
        FakeTimeProvider clock = new(new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero));
        CooldownManager cooldowns = new(clock);
        cooldowns.SetCooldown(Channel, Command, TimeSpan.FromSeconds(30));
        clock.Advance(TimeSpan.FromMilliseconds(17_500));

        TimeSpan remaining = cooldowns.GetRemainingCooldown(Channel, Command)!.Value;

        CooldownRemainingText.Format(remaining).Should().Be("13s");
    }
}
