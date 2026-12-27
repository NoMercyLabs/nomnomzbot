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
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Platform.Pipeline;

/// <summary>
/// A replayed activity shows the alert again. It never repeats a step that pays, takes or bans, and it counts
/// only what it really showed.
/// </summary>
public sealed class ReplayStepsTests
{
    private const string Flow = """
        {"steps":[
          {"action":{"type":"grant_currency"}},
          {"action":{"type":"ban"}},
          {"action":{"type":"song_request_favorite"}},
          {"action":{"type":"send_message"}}
        ]}
        """;

    private sealed class RecordingAction(string actionType, List<string> ran) : ICommandAction
    {
        public string ActionType => actionType;

        public LocalizedText Category => new("pipeline.category.chat");

        public LocalizedText Description => new("pipeline.stop.description");

        public Task<ActionResult> ExecuteAsync(
            PipelineExecutionContext ctx,
            ActionDefinition action
        )
        {
            ran.Add(actionType);
            return Task.FromResult(ActionResult.Success("done"));
        }
    }

    private static async Task<(List<string> Ran, PipelineExecutionResult Result)> RunAsync(
        bool replay
    )
    {
        List<string> ran = [];
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.Get(Arg.Any<Guid>()).Returns((ChannelContext?)null);
        PipelineEngine engine = new(
            Substitute.For<IApplicationDbContext>(),
            registry,
            [
                new RecordingAction("grant_currency", ran),
                new RecordingAction("ban", ran),
                new RecordingAction("song_request_favorite", ran),
                new RecordingAction("send_message", ran),
            ],
            [],
            Substitute.For<ITemplateResolver>(),
            NullLogger<PipelineEngine>.Instance,
            TimeProvider.System
        );

        PipelineExecutionResult result = await engine.ExecuteAsync(
            new()
            {
                BroadcasterId = Guid.CreateVersion7(),
                TriggeredByUserId = "u1",
                TriggeredByDisplayName = "Viewer",
                PipelineJson = Flow,
                MessageId = "m1",
                RawMessage = "",
                IsReplay = replay,
            }
        );
        return (ran, result);
    }

    [Fact]
    public async Task A_replayed_flow_pays_and_bans_nobody_and_counts_only_what_it_showed()
    {
        (List<string> ran, PipelineExecutionResult result) = await RunAsync(replay: true);

        ran.Should().Equal("song_request_favorite", "send_message");
        ReplaySteps
            .Tally(result)
            .Should()
            .Be(new EventResponseOutcome(1, 0, 1) { StepsSkipped = 2 });
    }

    [Fact]
    public async Task A_real_run_of_the_same_flow_runs_every_step()
    {
        (List<string> ran, _) = await RunAsync(replay: false);

        ran.Should().Equal("grant_currency", "ban", "song_request_favorite", "send_message");
    }
}
