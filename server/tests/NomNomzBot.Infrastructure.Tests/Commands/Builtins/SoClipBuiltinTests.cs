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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Infrastructure.Commands.Builtins;
using NomNomzBot.Infrastructure.Stream.Clips;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Commands.Builtins;

/// <summary><c>!soclip</c>: the regular shoutout step with a clip of the target, listed only while the clip overlay is open.</summary>
public sealed class SoClipBuiltinTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000c164");

    private sealed class Rig
    {
        public required SoClipBuiltin Sut { get; init; }
        public required ICommandAction Shoutout { get; init; }
        public List<ActionDefinition> Steps { get; } = [];
        public List<PipelineExecutionContext> Contexts { get; } = [];
    }

    private static Rig Build(bool overlayAvailable)
    {
        ICommandAction shoutout = Substitute.For<ICommandAction>();
        shoutout.ActionType.Returns("shoutout");
        IShoutoutClipPlayer player = Substitute.For<IShoutoutClipPlayer>();
        player.IsAvailableAsync(Channel, Arg.Any<CancellationToken>()).Returns(overlayAvailable);
        Rig rig = new() { Sut = new([shoutout], player), Shoutout = shoutout };
        shoutout
            .ExecuteAsync(Arg.Any<PipelineExecutionContext>(), Arg.Any<ActionDefinition>())
            .Returns(call =>
            {
                rig.Contexts.Add(call.Arg<PipelineExecutionContext>());
                rig.Steps.Add(call.Arg<ActionDefinition>());
                return ActionResult.Success("shoutout sent");
            });
        return rig;
    }

    private static BuiltinCommandContext Context(string args) =>
        new()
        {
            BroadcasterId = Channel,
            TriggeringUserId = "tw-1",
            TriggeringUserDisplayName = "Viewer",
            TriggeringUserLogin = "viewer",
            MessageId = "m1",
            Args = args,
        };

    [Fact]
    public async Task The_command_runs_the_shoutout_step_with_the_target_tts_and_clip_on()
    {
        Rig rig = Build(overlayAvailable: true);

        Result<string> reply = await rig.Sut.ExecuteAsync(Context("@TargetFour"));

        reply.IsSuccess.Should().BeTrue();
        rig.Steps.Should().ContainSingle();
        ActionDefinition step = rig.Steps[0];
        step.GetString("user_id").Should().Be("TargetFour");
        step.GetBool("tts").Should().BeTrue();
        step.GetBool("clip").Should().BeTrue();
        rig.Contexts[0].BroadcasterId.Should().Be(Channel);
        rig.Contexts[0].MessageId.Should().Be("m1");
    }

    [Fact]
    public async Task Without_a_target_nothing_is_shouted_out()
    {
        Rig rig = Build(overlayAvailable: true);

        Result<string> reply = await rig.Sut.ExecuteAsync(Context("   "));

        reply.Value.Should().Contain("!soclip");
        rig.Steps.Should().BeEmpty();
    }

    [Fact]
    public async Task The_command_is_listed_while_the_overlay_is_open_and_hidden_when_it_is_not()
    {
        Rig open = Build(overlayAvailable: true);
        Rig closed = Build(overlayAvailable: false);

        (await open.Sut.IsAvailableToAsync(Context(""))).Should().BeTrue();
        (await closed.Sut.IsAvailableToAsync(Context(""))).Should().BeFalse();
    }

    [Fact]
    public async Task With_the_overlay_closed_the_command_still_runs_the_plain_shoutout_step()
    {
        Rig rig = Build(overlayAvailable: false);

        Result<string> reply = await rig.Sut.ExecuteAsync(Context("targetfour"));

        reply.IsSuccess.Should().BeTrue();
        rig.Steps.Should().ContainSingle();
        rig.Steps[0].GetString("user_id").Should().Be("targetfour");
    }
}
