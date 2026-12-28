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
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform;
using NSubstitute;
using PipelineEntity = NomNomzBot.Domain.Commands.Entities.Pipeline;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// A request for the YouTube channel (automation token, event response test) sees only that channel's rows. The
/// streamer's pipelines and commands, kept on the Twitch channel, still run there; nobody else's do.
/// </summary>
public sealed class CommandInvokerLinkedChannelTests : IDisposable
{
    private const string Graph = "{\"steps\":[{\"type\":\"send_message\"}]}";
    private readonly LinkedChannelsDatabase _database = new();
    private readonly List<PipelineRequest> _runs = [];

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task A_twitch_pipeline_runs_in_the_youtube_chat_from_a_youtube_request()
    {
        Guid pipelineId = await SavePipelineAsync(LinkedChannelsDatabase.Twitch);

        Result<InvocationOutcome> result = await InvokeFromYouTubeAsync(
            new(BindingTargetKind.Pipeline, pipelineId.ToString())
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        RanInYouTubeChat(pipelineId);
    }

    [Fact]
    public async Task A_twitch_command_runs_its_pipeline_in_the_youtube_chat_from_a_youtube_request()
    {
        Guid pipelineId = await SavePipelineAsync(LinkedChannelsDatabase.Twitch);
        Guid commandId = await SaveCommandAsync(LinkedChannelsDatabase.Twitch, pipelineId);

        Result<InvocationOutcome> result = await InvokeFromYouTubeAsync(
            new(BindingTargetKind.Command, commandId.ToString())
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        RanInYouTubeChat(pipelineId);
    }

    [Fact]
    public async Task The_youtube_channels_own_command_runs_its_own_pipeline()
    {
        Guid pipelineId = await SavePipelineAsync(LinkedChannelsDatabase.YouTube);
        Guid commandId = await SaveCommandAsync(LinkedChannelsDatabase.YouTube, pipelineId);

        Result<InvocationOutcome> result = await InvokeFromYouTubeAsync(
            new(BindingTargetKind.Command, commandId.ToString())
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        RanInYouTubeChat(pipelineId);
    }

    [Fact]
    public async Task Another_streamers_pipeline_is_refused()
    {
        Guid pipelineId = await SavePipelineAsync(LinkedChannelsDatabase.UnlinkedYouTube);

        await RefusedAsync(new(BindingTargetKind.Pipeline, pipelineId.ToString()));
    }

    [Fact]
    public async Task Another_streamers_command_is_refused()
    {
        Guid pipelineId = await SavePipelineAsync(LinkedChannelsDatabase.UnlinkedYouTube);
        Guid commandId = await SaveCommandAsync(LinkedChannelsDatabase.UnlinkedYouTube, pipelineId);

        await RefusedAsync(new(BindingTargetKind.Command, commandId.ToString()));
    }

    [Fact]
    public async Task A_deleted_pipeline_is_refused()
    {
        Guid pipelineId = await SavePipelineAsync(LinkedChannelsDatabase.Twitch, DateTime.UtcNow);

        await RefusedAsync(new(BindingTargetKind.Pipeline, pipelineId.ToString()));
    }

    [Fact]
    public async Task A_deleted_command_is_refused()
    {
        Guid pipelineId = await SavePipelineAsync(LinkedChannelsDatabase.Twitch);
        Guid commandId = await SaveCommandAsync(
            LinkedChannelsDatabase.Twitch,
            pipelineId,
            DateTime.UtcNow
        );

        await RefusedAsync(new(BindingTargetKind.Command, commandId.ToString()));
    }

    private async Task RefusedAsync(BindingTarget target)
    {
        Result<InvocationOutcome> result = await InvokeFromYouTubeAsync(target);

        result.ErrorCode.Should().Be("NOT_FOUND");
        _runs.Should().BeEmpty();
    }

    private void RanInYouTubeChat(Guid pipelineId)
    {
        PipelineRequest run = _runs.Should().ContainSingle().Subject;
        run.PipelineId.Should().Be(pipelineId);
        run.PipelineJson.Should().Be(Graph);
        run.BroadcasterId.Should().Be(LinkedChannelsDatabase.YouTube);
    }

    private async Task<Result<InvocationOutcome>> InvokeFromYouTubeAsync(BindingTarget target)
    {
        IPipelineEngine engine = Substitute.For<IPipelineEngine>();
        engine
            .ExecuteAsync(Arg.Do<PipelineRequest>(_runs.Add), Arg.Any<CancellationToken>())
            .Returns(
                new PipelineExecutionResult
                {
                    ExecutionId = "run-1",
                    Outcome = PipelineOutcome.Completed,
                    Duration = TimeSpan.Zero,
                }
            );
        await using AppDbContext db = _database.NewRequestContext(LinkedChannelsDatabase.YouTube);
        CommandInvokerRig rig = CommandInvokerRig.Build(db, engine, LinkedChannelsDatabase.YouTube);
        return await rig.Invoker.InvokeAsync(
            LinkedChannelsDatabase.YouTube,
            target,
            new("UC-1", "Viewer One", "", "automation", "viewer")
        );
    }

    private async Task<Guid> SavePipelineAsync(Guid channel, DateTime? deletedAt = null)
    {
        PipelineEntity pipeline = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = channel,
            Name = "welcome",
            IsEnabled = true,
            GraphJsonCache = Graph,
            DeletedAt = deletedAt,
        };
        await using AppDbContext db = _database.NewContext();
        db.Pipelines.Add(pipeline);
        await db.SaveChangesAsync();
        return pipeline.Id;
    }

    private async Task<Guid> SaveCommandAsync(
        Guid channel,
        Guid pipelineId,
        DateTime? deletedAt = null
    )
    {
        Command command = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = channel,
            Name = "welcome",
            NameNormalized = "welcome",
            Tier = "pipeline",
            PipelineId = pipelineId,
            IsEnabled = true,
            DeletedAt = deletedAt,
        };
        await using AppDbContext db = _database.NewContext();
        db.Commands.Add(command);
        await db.SaveChangesAsync();
        return command.Id;
    }
}
