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

namespace NomNomzBot.Api.Tests.Capability;

/// <summary>What the registered built-in commands say they take, over every one of them.</summary>
public sealed class BuiltinArgumentTests
{
    private static readonly List<IBuiltinCommand> Builtins =
    [
        .. CapabilityContainer
            .RegisteredImplementationsOf(typeof(IBuiltinCommand))
            .Select(CapabilityContainer.Create<IBuiltinCommand>),
    ];

    // "?" marks an argument that may be left out; a choice lists its options and what each one takes next.
    [Theory]
    [InlineData("soclip", "user")]
    [InlineData("followage", "user?")]
    [InlineData("whisper", "user text:message")]
    [InlineData("volume", "number:volume?")]
    [InlineData("uptime", "")]
    [InlineData("permit", "user text:permission number:minutes?")]
    [InlineData("whitelist", "user level(subscriber[]|vip[]|moderator[])")]
    [InlineData(
        "quote",
        "action(add[text:quote]|edit[number:number text:quote]|del[number:number])?"
    )]
    public void A_built_in_declares_what_it_takes_in_order(string key, string expected)
    {
        IBuiltinCommand builtin = Builtins.Single(candidate => candidate.BuiltinKey == key);

        Describe(builtin.Arguments).Should().Be(expected);
    }

    [Fact]
    public void An_argument_that_may_be_left_out_never_comes_before_a_required_one()
    {
        IEnumerable<string> broken = Builtins
            .Where(builtin =>
                builtin
                    .Arguments.SkipWhile(argument => argument.Required == true)
                    .Any(argument => argument.Required == true)
            )
            .Select(builtin => builtin.BuiltinKey);

        broken.Should().BeEmpty();
    }

    [Fact]
    public void Only_a_choice_has_options_and_every_choice_has_them()
    {
        IEnumerable<string> broken = Builtins
            .Where(builtin =>
                builtin.Arguments.Any(argument =>
                    argument.Kind == CommandArgumentKinds.Choice != argument.Options.Count > 0
                )
            )
            .Select(builtin => builtin.BuiltinKey);

        broken.Should().BeEmpty();
    }

    private static string Describe(IReadOnlyList<CommandArgument> arguments) =>
        string.Join(' ', arguments.Select(Describe));

    private static string Describe(CommandArgument argument)
    {
        IEnumerable<string> options = argument.Options.Select(option =>
            $"{option.Value}[{Describe(option.Arguments)}]"
        );
        string shape = argument.Kind switch
        {
            CommandArgumentKinds.User => argument.Name,
            CommandArgumentKinds.Choice => $"{argument.Name}({string.Join('|', options)})",
            _ => $"{argument.Kind}:{argument.Name}",
        };
        return argument.Required == true ? shape : $"{shape}?";
    }
}
