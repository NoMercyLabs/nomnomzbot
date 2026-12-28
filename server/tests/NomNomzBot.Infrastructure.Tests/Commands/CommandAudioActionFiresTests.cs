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
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Sound.PipelineActions;
using NomNomzBot.Infrastructure.Tests.AutomationApi;
using NomNomzBot.Infrastructure.Tests.Platform.Pipeline;
using NSubstitute;
using PipelineEntity = NomNomzBot.Domain.Commands.Entities.Pipeline;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// S-REACTION-ALL / issue 19: a command bound to a pipeline with a <c>play_sound</c> step plays the clip when
/// it fires, through the real invoker, the real engine and the real <see cref="PlaySoundAction"/>. A
/// reply-only command saved before any action existed still sends its reply and plays nothing.
/// </summary>
public sealed class CommandAudioActionFiresTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000f901");
    private static readonly Guid PipelineId = Guid.Parse("0192a000-0000-7000-8000-00000000f902");
    private static readonly Guid ClipId = Guid.Parse("0192a000-0000-7000-8000-00000000f903");
    private const string AudioGraph =
        """{"steps":[{"action":{"type":"play_sound","clip":"airhorn"}}]}""";

    private sealed record Rig(
        CommandInvokerRig Invoker,
        AutomationTestDbContext Db,
        ISoundClipOverlayNotifier Overlay
    );

    private static Rig Build()
    {
        AutomationTestDbContext db = AutomationTestDbContext.New();
        db.Pipelines.Add(
            new PipelineEntity
            {
                Id = PipelineId,
                BroadcasterId = Channel,
                Name = "airhorn",
                IsEnabled = true,
                GraphJsonCache = AudioGraph,
            }
        );
        db.SaveChanges();

        // The engine reads a bound pipeline's step rows from its own database, as the live bot does.
        PipelineTreeExecutionTestDbContext steps = PipelineTreeExecutionTestDbContext.New();
        steps.PipelineSteps.Add(
            new PipelineStep
            {
                Id = Guid.NewGuid(),
                PipelineId = PipelineId,
                BroadcasterId = Channel,
                Order = 0,
                ActionType = "play_sound",
                ConfigJson = """{"type":"play_sound","clip":"airhorn"}""",
                IsEnabled = true,
            }
        );
        steps.SaveChanges();

        ISoundClipService clips = Substitute.For<ISoundClipService>();
        clips
            .ResolveForPlaybackAsync(
                Channel,
                "airhorn",
                Arg.Any<int?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new SoundPlaybackDto(ClipId, "/clips/airhorn.mp3", 80, 1200)));
        ISoundClipOverlayNotifier overlay = Substitute.For<ISoundClipOverlayNotifier>();
        IOverlayAudioLane lane = Substitute.For<IOverlayAudioLane>();

        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.Get(Arg.Any<Guid>()).Returns((ChannelContext?)null);
        ITemplateResolver templates = Substitute.For<ITemplateResolver>();
        templates
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call => Task.FromResult(call.Arg<string>()));
        PipelineEngine engine = new(
            steps,
            registry,
            [new PlaySoundAction(clips, overlay, lane, registry)],
            [],
            templates,
            NullLogger<PipelineEngine>.Instance,
            TimeProvider.System
        );

        return new Rig(CommandInvokerRig.Build(db, engine, Channel), db, overlay);
    }

    private static Guid AddCommand(Rig rig, string tier, Guid? pipelineId, string? reply)
    {
        Guid id = Guid.NewGuid();
        rig.Db.Commands.Add(
            new Command
            {
                Id = id,
                BroadcasterId = Channel,
                Name = "horn",
                NameNormalized = "horn",
                Tier = tier,
                TemplateResponse = reply,
                PipelineId = pipelineId,
                IsEnabled = true,
                MinPermissionLevel = 100,
            }
        );
        rig.Db.SaveChanges();
        return id;
    }

    private static Task<Result<InvocationOutcome>> FireAsync(Rig rig, Guid id) =>
        rig.Invoker.Invoker.InvokeAsync(
            Channel,
            new BindingTarget(BindingTargetKind.Command, id.ToString()),
            new InvocationContext(null, null, "", "chat")
        );

    [Fact]
    public async Task A_command_bound_to_a_pipeline_with_a_play_sound_step_plays_the_clip_when_it_fires()
    {
        Rig rig = Build();
        Guid id = AddCommand(rig, "pipeline", PipelineId, reply: null);

        Result<InvocationOutcome> result = await FireAsync(rig, id);

        result.Value.Succeeded.Should().BeTrue();
        await rig
            .Overlay.Received(1)
            .PlaySoundAsync(
                Channel,
                Arg.Is<SoundPlaybackDto>(p => p.ClipId == ClipId && p.Volume == 80),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task An_old_reply_only_command_still_sends_its_reply_and_plays_no_sound()
    {
        Rig rig = Build();
        Guid id = AddCommand(rig, "template", pipelineId: null, reply: "hello");

        Result<InvocationOutcome> result = await FireAsync(rig, id);

        result.Value.Succeeded.Should().BeTrue();
        await rig
            .Invoker.Chat.Received(1)
            .SendMessageAsync(Channel, "resolved:hello", Arg.Any<CancellationToken>());
        await rig.Overlay.DidNotReceiveWithAnyArgs().PlaySoundAsync(default, default!, default);
    }
}
