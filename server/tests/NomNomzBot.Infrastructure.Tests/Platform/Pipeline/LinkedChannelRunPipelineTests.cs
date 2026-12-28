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

using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Platform.Pipeline.CoreActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Platform.Pipeline;

/// <summary>
/// A run in the YouTube chat, started by a request for that channel, uses the pipelines of the streamer's main
/// channel: its steps, its inputs and the pipelines it calls. It never reaches another streamer's.
/// </summary>
public sealed class LinkedChannelRunPipelineTests : IDisposable
{
    private readonly LinkedChannelsDatabase _database = new();
    private readonly RecordingAction _recorded = new();

    public void Dispose() => _database.Dispose();

    [Theory]
    [InlineData("inline")]
    [InlineData("detached")]
    public async Task A_main_channel_pipeline_calls_another_one_in_the_youtube_chat(string mode)
    {
        Guid callee = await SaveAsync(LinkedChannelsDatabase.Twitch, RecordingAction.Type, "{}");
        Guid caller = await SaveCallerAsync(callee, mode);

        PipelineExecutionResult result = await RunInYouTubeAsync(caller);

        result.Outcome.Should().Be(PipelineOutcome.Completed, result.ErrorMessage);
        _recorded.Runs.Should().ContainSingle();
        _recorded.Runs[0].Channel.Should().Be(LinkedChannelsDatabase.YouTube);
    }

    [Theory]
    [InlineData("inline")]
    [InlineData("detached")]
    public async Task Another_streamers_pipeline_is_never_called(string mode)
    {
        Guid callee = await SaveAsync(
            LinkedChannelsDatabase.UnlinkedYouTube,
            RecordingAction.Type,
            "{}"
        );
        Guid caller = await SaveCallerAsync(callee, mode);

        PipelineExecutionResult result = await RunInYouTubeAsync(caller);

        result.StepLogs.Should().ContainSingle(step => !step.Succeeded);
        _recorded.Runs.Should().BeEmpty();
    }

    [Fact]
    public async Task A_main_channel_pipeline_gets_the_default_of_its_declared_input()
    {
        string inputs = JsonSerializer.Serialize(
            new[]
            {
                new PipelineInputDefinition(
                    "greeting",
                    "text",
                    false,
                    JsonSerializer.SerializeToElement("hi there"),
                    "What the bot says"
                ),
            }
        );
        Guid pipeline = await SaveAsync(
            LinkedChannelsDatabase.Twitch,
            RecordingAction.Type,
            "{}",
            inputs
        );

        await RunInYouTubeAsync(pipeline);

        _recorded.Runs.Should().ContainSingle();
        _recorded.Runs[0].Greeting.Should().Be("hi there");
    }

    private Task<Guid> SaveCallerAsync(Guid callee, string mode) =>
        SaveAsync(
            LinkedChannelsDatabase.Twitch,
            "run_pipeline",
            JsonSerializer.Serialize(new { pipeline = callee.ToString(), mode })
        );

    private async Task<Guid> SaveAsync(
        Guid channel,
        string actionType,
        string configJson,
        string? inputsJson = null
    )
    {
        Guid pipelineId = Guid.CreateVersion7();
        await using AppDbContext db = _database.NewContext();
        db.Pipelines.Add(
            new()
            {
                Id = pipelineId,
                BroadcasterId = channel,
                Name = $"pipeline-{pipelineId:N}",
                ParameterNamesJson = inputsJson,
            }
        );
        db.PipelineSteps.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                PipelineId = pipelineId,
                BroadcasterId = channel,
                ActionType = actionType,
                ConfigJson = configJson,
                IsEnabled = true,
            }
        );
        await db.SaveChangesAsync();
        return pipelineId;
    }

    private async Task<PipelineExecutionResult> RunInYouTubeAsync(Guid pipelineId)
    {
        await using AppDbContext db = _database.NewRequestContext(LinkedChannelsDatabase.YouTube);
        IServiceProvider services = Substitute.For<IServiceProvider>();
        PipelineEngine engine = new(
            db,
            Substitute.For<IChannelRegistry>(),
            [
                _recorded,
                new RunPipelineAction(
                    services,
                    db,
                    new DetachedWork(NullLogger<DetachedWork>.Instance)
                ),
            ],
            [],
            TestTemplateResolver.Create(),
            NullLogger<PipelineEngine>.Instance,
            TimeProvider.System
        );
        services.GetService(typeof(IPipelineEngine)).Returns(engine);
        return await engine.ExecuteAsync(
            new()
            {
                BroadcasterId = LinkedChannelsDatabase.YouTube,
                PipelineId = pipelineId,
                TriggeredByUserId = "UC-1",
                TriggeredByDisplayName = "Viewer",
                MessageId = "message-1",
                RawMessage = "!go",
            }
        );
    }

    private sealed class RecordingAction : ICommandAction
    {
        public const string Type = "record_run";

        public List<(Guid Channel, string? Greeting)> Runs { get; } = [];
        public string ActionType => Type;
        public LocalizedText Category => new("pipeline.category.test_fixture");
        public LocalizedText Description => new("pipeline.test_fixture.description");

        public Task<ActionResult> ExecuteAsync(
            PipelineExecutionContext ctx,
            ActionDefinition action
        )
        {
            Runs.Add((ctx.BroadcasterId, ctx.Variables.GetValueOrDefault("greeting")));
            return Task.FromResult(ActionResult.Success());
        }
    }
}
