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
using NomNomzBot.Infrastructure.Commands.Builtins;

namespace NomNomzBot.Infrastructure.Tests.Commands.Builtins;

/// <summary><c>!bot</c> tells viewers which bot this is and where to find it, in every tone.</summary>
public sealed class BotBuiltinTests
{
    [Theory]
    [InlineData("informative")]
    [InlineData("friendly")]
    [InlineData("sassy")]
    [InlineData("hype")]
    [InlineData("chill")]
    public async Task Every_tone_names_the_bot_and_ends_with_its_link(string tone)
    {
        BotBuiltin sut = new(TestBuiltinComposer.Create());

        Result<string> result = await sut.ExecuteAsync(
            new()
            {
                BroadcasterId = Guid.Parse("0192a000-0000-7000-8000-00000000d002"),
                TriggeringUserId = "viewer-1",
                TriggeringUserDisplayName = "Viewer",
                Args = "",
                Personality = tone,
            }
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().ContainEquivalentOf("NomNomzBot").And.EndWith(" https://nomnomz.bot");
    }
}
