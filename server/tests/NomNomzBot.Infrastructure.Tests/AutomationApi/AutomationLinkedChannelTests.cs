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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Music;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Infrastructure.AutomationApi;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Commands;
using NomNomzBot.Infrastructure.Tests.Platform;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.AutomationApi;

/// <summary>
/// A key made on the YouTube channel uses the pipelines and commands of that channel and of the streamer's main
/// channel, with the same rights check. Another streamer's stay out of reach.
/// </summary>
public sealed class AutomationLinkedChannelTests : IDisposable
{
    private readonly LinkedChannelsDatabase _database = new();
    private readonly TaskCompletionSource<PipelineRequest> _run = new(
        TaskCreationOptions.RunContinuationsAsynchronously
    );

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task The_lists_hold_both_channels_and_no_stranger()
    {
        await SaveAsync(LinkedChannelsDatabase.Twitch, "main");
        await SaveAsync(LinkedChannelsDatabase.YouTube, "own");
        await SaveAsync(LinkedChannelsDatabase.UnlinkedYouTube, "stranger");
        await using AppDbContext db = _database.NewRequestContext(LinkedChannelsDatabase.YouTube);
        AutomationCommandService service = Service(db, mayBroadcast: true);

        Result<IReadOnlyList<AutomationPipelineRef>> pipelines = await service.ListPipelinesAsync(
            Key()
        );
        Result<IReadOnlyList<AutomationCommandRef>> commands = await service.ListCommandsAsync(
            Key()
        );

        pipelines.Value.Select(pipeline => pipeline.Name).Should().Equal("main", "own");
        commands.Value.Select(command => command.Name).Should().Equal("main", "own");
    }

    [Theory]
    [InlineData("id", true)]
    [InlineData("id", false)]
    [InlineData("command", true)]
    [InlineData("command", false)]
    public async Task A_pipeline_of_either_channel_runs_in_the_youtube_chat(
        string way,
        bool onMainChannel
    )
    {
        Guid channel = onMainChannel switch
        {
            true => LinkedChannelsDatabase.Twitch,
            false => LinkedChannelsDatabase.YouTube,
        };
        (Guid pipelineId, Guid commandId) = await SaveAsync(channel, "welcome");

        Result<AutomationInvokeResult> result = await InvokeAsync(
            way switch
            {
                "id" => new() { PipelineId = pipelineId },
                _ => new() { Kind = "command", Id = commandId.ToString() },
            }
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        await RanInYouTubeAsync(pipelineId);
    }

    [Fact]
    public async Task A_name_that_both_channels_hold_runs_the_main_channels_pipeline()
    {
        await SaveAsync(LinkedChannelsDatabase.YouTube, "welcome");
        (Guid mainPipeline, _) = await SaveAsync(LinkedChannelsDatabase.Twitch, "welcome");

        Result<AutomationInvokeResult> result = await InvokeAsync(
            new() { PipelineName = "welcome" }
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        await RanInYouTubeAsync(mainPipeline);
    }

    [Fact]
    public async Task Another_streamers_pipeline_and_command_are_not_found()
    {
        (Guid pipelineId, Guid commandId) = await SaveAsync(
            LinkedChannelsDatabase.UnlinkedYouTube,
            "stranger"
        );

        Result<AutomationInvokeResult> pipeline = await InvokeAsync(
            new() { PipelineId = pipelineId }
        );
        Result<AutomationInvokeResult> command = await InvokeAsync(
            new() { Kind = "command", Id = commandId.ToString() }
        );

        pipeline.ErrorCode.Should().Be("NOT_FOUND");
        command.ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task A_main_channel_pipeline_that_starts_the_stream_needs_the_broadcast_right()
    {
        // Only the saved step row names the step: the cached graph does not.
        (Guid pipelineId, _) = await SaveAsync(
            LinkedChannelsDatabase.Twitch,
            "go live",
            "obs_streaming"
        );

        Result<AutomationInvokeResult> result = await InvokeAsync(
            new() { PipelineId = pipelineId },
            mayBroadcast: false
        );

        result.ErrorCode.Should().Be("FORBIDDEN");
        _run.Task.IsCompleted.Should().BeFalse();
    }

    private async Task RanInYouTubeAsync(Guid pipelineId)
    {
        PipelineRequest run = await _run.Task.WaitAsync(TimeSpan.FromSeconds(10));
        run.PipelineId.Should().Be(pipelineId);
        run.BroadcasterId.Should().Be(LinkedChannelsDatabase.YouTube);
    }

    private static AutomationPrincipal Key() =>
        new(LinkedChannelsDatabase.YouTube, Guid.NewGuid(), "deck-token", ["invoke", "read"], null);

    private async Task<Result<AutomationInvokeResult>> InvokeAsync(
        AutomationInvokeRequest request,
        bool mayBroadcast = true
    )
    {
        await using AppDbContext db = _database.NewRequestContext(LinkedChannelsDatabase.YouTube);
        Guid tokenId = Guid.CreateVersion7();
        db.AutomationApiTokens.Add(
            new()
            {
                Id = tokenId,
                BroadcasterId = LinkedChannelsDatabase.YouTube,
                Name = $"deck-{tokenId:N}",
                TokenHash = tokenId.ToString("N"),
                TokenPrefix = "nnzb_ak_test",
                CreatedByUserId = LinkedChannelsDatabase.Streamer,
            }
        );
        await db.SaveChangesAsync();
        return await Service(db, mayBroadcast)
            .InvokePipelineAsync(Key() with { TokenId = tokenId }, request);
    }

    // The background run gets a context of its own, as a fresh scope does in the running bot.
    private AutomationCommandService Service(AppDbContext db, bool mayBroadcast)
    {
        IPipelineEngine engine = Substitute.For<IPipelineEngine>();
        engine
            .ExecuteAsync(
                Arg.Do<PipelineRequest>(run => _run.TrySetResult(run)),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                new PipelineExecutionResult
                {
                    ExecutionId = "run-1",
                    Outcome = PipelineOutcome.Completed,
                    Duration = TimeSpan.Zero,
                }
            );
        CommandInvokerRig rig = CommandInvokerRig.Build(
            _database.NewContext(),
            engine,
            LinkedChannelsDatabase.YouTube
        );
        IServiceScopeFactory scopes = new ServiceCollection()
            .AddSingleton<ICommandInvoker>(rig.Invoker)
            .BuildServiceProvider()
            .GetRequiredService<IServiceScopeFactory>();
        IActionAuthorizationService rights = Substitute.For<IActionAuthorizationService>();
        rights
            .AuthorizeActionAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(mayBroadcast));
        IRateLimiterPartitionStore limiter = Substitute.For<IRateLimiterPartitionStore>();
        limiter
            .AcquireAsync(
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<TimeSpan>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(new RateLimitLease(true, 10, TimeSpan.Zero));
        return new(
            db,
            scopes,
            limiter,
            Substitute.For<IChatProvider>(),
            Substitute.For<ITwitchWhispersApi>(),
            rig.Bots,
            Substitute.For<IMusicService>(),
            Substitute.For<IMusicProviderManageApi>(),
            new AutomationStepAccess(scopes, rights),
            Substitute.For<IObsControlService>(),
            new OutboundSanctionAccessor(),
            TimeProvider.System,
            new DetachedWork(NullLogger<DetachedWork>.Instance),
            NullLogger<AutomationCommandService>.Instance
        );
    }

    /// <summary>A pipeline with one saved step, and a command of the same name that runs it.</summary>
    private async Task<(Guid PipelineId, Guid CommandId)> SaveAsync(
        Guid channel,
        string name,
        string actionType = "send_message"
    )
    {
        Guid pipelineId = Guid.CreateVersion7();
        Guid commandId = Guid.CreateVersion7();
        await using AppDbContext db = _database.NewContext();
        db.Pipelines.Add(
            new()
            {
                Id = pipelineId,
                BroadcasterId = channel,
                Name = name,
                GraphJsonCache = "{\"steps\":[]}",
            }
        );
        db.PipelineSteps.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                PipelineId = pipelineId,
                BroadcasterId = channel,
                ActionType = actionType,
                ConfigJson = "{}",
            }
        );
        db.Commands.Add(
            new()
            {
                Id = commandId,
                BroadcasterId = channel,
                Name = name,
                NameNormalized = name,
                Tier = "pipeline",
                PipelineId = pipelineId,
                IsEnabled = true,
            }
        );
        await db.SaveChangesAsync();
        return (pipelineId, commandId);
    }
}
