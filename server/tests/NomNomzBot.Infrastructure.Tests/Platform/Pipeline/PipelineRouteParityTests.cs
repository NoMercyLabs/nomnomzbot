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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Platform.Pipeline.CoreActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Platform.Pipeline;

/// <summary>
/// One pipeline runs the same way whatever route loads it: saved step rows (commands), the saved graph
/// cache with no rows (timers and rewards), or an unsaved draft (a dashboard test run). The pipeline holds
/// a role check, chance 0 and chance 1, a Not, a wait and a <c>{name}</c> switch; each route pauses at the
/// wait, keeps the paused run, and finishes the rest only when the event arrives.
/// </summary>
public sealed class PipelineRouteParityTests
{
    private static readonly Guid TestChannel = Guid.Parse("0192a000-0000-7000-8000-0000000000f7");
    private const string ResumeEvent = "round_started";

    /// <summary>The graph every route runs. Step ids are not GUIDs, like a graph saved by an older editor.</summary>
    private const string Graph = """
        {"steps":[
          {"id":"s1","order":0,"action":{"type":"record","label":"mod-only"},"condition":{"type":"user_role","min_role":"moderator"}},
          {"id":"s2","order":1,"action":{"type":"record","label":"vip-ok"},"condition":{"type":"user_role","min_role":"vip"}},
          {"id":"s3","order":2,"action":{"type":"record","label":"chance-0"},"condition":{"type":"random","chance":0}},
          {"id":"s4","order":3,"action":{"type":"record","label":"chance-1"},"condition":{"type":"random","chance":1}},
          {"id":"s5","order":4,"action":{"type":"record","label":"not-chance-0"},"condition":{"type":"random","chance":0,"negate":true}},
          {"id":"s6","order":5,"action":{"type":"wait_for_event","event_name":"round_started","timeout_seconds":60}},
          {"id":"s7","order":6,"block_kind":"switch","block_config":{"value":"{game}"},"action":{"type":"noop"}},
          {"id":"s8","parent_step_id":"s7","order":0,"block_kind":"switch_case","block_config":{"match":"go"},"action":{"type":"noop"}},
          {"id":"s9","parent_step_id":"s8","order":0,"action":{"type":"record","label":"case-go"}},
          {"id":"s10","parent_step_id":"s7","order":1,"block_kind":"switch_case","block_config":{"match":"chess"},"action":{"type":"noop"}},
          {"id":"s11","parent_step_id":"s10","order":0,"action":{"type":"record","label":"case-chess"}},
          {"id":"s12","order":7,"action":{"type":"record","label":"after"}}
        ]}
        """;

    public enum Route
    {
        Rows,
        Cache,
        Draft,
    }

    private sealed class RecordAction(List<string> sink) : ICommandAction
    {
        public string ActionType => "record";
        public LocalizedText Category => new("pipeline.category.test_fixture");
        public LocalizedText Description => new("pipeline.test_fixture.description");

        public Task<ActionResult> ExecuteAsync(
            PipelineExecutionContext ctx,
            ActionDefinition action
        )
        {
            sink.Add(action.GetString("label") ?? "-");
            return Task.FromResult(ActionResult.Success());
        }
    }

    private static PipelineEngine CreateEngine(
        PipelineTreeExecutionTestDbContext db,
        List<string> sink
    )
    {
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.Get(Arg.Any<Guid>()).Returns((ChannelContext?)null);

        ITemplateResolver resolver = Substitute.For<ITemplateResolver>();
        resolver
            .ResolveAsync(
                Arg.Any<string>(),
                Arg.Any<IDictionary<string, string>>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci => Task.FromResult((string)ci[0]));

        List<ICommandAction> actions =
        [
            new StopAction(),
            new SetVariableAction(),
            new WaitForEventAction(resolver),
            new RecordAction(sink),
        ];
        ICommandCondition[] conditions = [new UserRoleCondition(), new RandomCondition()];

        return new(
            db,
            registry,
            actions,
            conditions,
            resolver,
            NullLogger<PipelineEngine>.Instance,
            TimeProvider.System
        );
    }

    /// <summary>Saves what the route reads and returns the request that starts the run.</summary>
    private static async Task<PipelineRequest> ArrangeRouteAsync(
        PipelineTreeExecutionTestDbContext db,
        Route route
    )
    {
        Guid pipelineId = Guid.NewGuid();
        db.Pipelines.Add(
            new()
            {
                Id = pipelineId,
                BroadcasterId = TestChannel,
                Name = "parity",
                GraphJsonCache = Graph,
            }
        );
        if (route == Route.Rows)
        {
            PipelineDefinition definition = JsonSerializer.Deserialize<PipelineDefinition>(Graph)!;
            List<PipelineStep> rows = PipelineDraftRows.Build(definition, TestChannel);
            foreach (PipelineStep row in rows)
                row.PipelineId = pipelineId;
            db.PipelineSteps.AddRange(rows);
        }
        await db.SaveChangesAsync();

        return new()
        {
            BroadcasterId = TestChannel,
            PipelineId = route switch
            {
                Route.Draft => null,
                _ => pipelineId,
            },
            PipelineJson = route switch
            {
                Route.Rows => "{}",
                _ => Graph,
            },
            RunInlineGraphAsTree = route == Route.Draft,
            TestRunOfPipelineId = route switch
            {
                Route.Draft => pipelineId,
                _ => null,
            },
            TriggeredByUserId = "0192a000-0000-7000-8000-00000000abcd",
            TriggeredByDisplayName = "TestUser",
            RawMessage = "",
            InitialVariables = new() { ["user.role"] = "vip", ["game"] = "chess" },
        };
    }

    [Theory]
    [InlineData(Route.Rows)]
    [InlineData(Route.Cache)]
    [InlineData(Route.Draft)]
    public async Task EveryRoute_PausesAtTheWait_AndFinishesTheSameWayWhenTheEventArrives(
        Route route
    )
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        PipelineRequest request = await ArrangeRouteAsync(db, route);
        List<string> recorded = [];
        PipelineEngine engine = CreateEngine(db, recorded);

        PipelineExecutionResult first = await engine.ExecuteAsync(request);

        first.Outcome.Should().Be(PipelineOutcome.Suspended);
        recorded.Should().Equal("vip-ok", "chance-1", "not-chance-0");
        PipelineRunState parked = await db
            .PipelineRunStates.AsNoTracking()
            .SingleAsync(r => r.Id == first.SuspendedRunStateId!.Value);
        parked.Status.Should().Be("suspended");
        parked.WaitEventName.Should().Be(ResumeEvent);

        // A fresh engine stands in for a restart: the paused run must come back from the stored row alone.
        List<string> afterRestart = [];
        PipelineEngine restarted = CreateEngine(db, afterRestart);
        int resumed = await restarted.ResumeSuspendedRunsForEventAsync(
            TestChannel,
            ResumeEvent,
            new Dictionary<string, string>()
        );

        resumed.Should().Be(1);
        afterRestart.Should().Equal("case-chess", "after");
        PipelineRunState finished = await db
            .PipelineRunStates.AsNoTracking()
            .SingleAsync(r => r.Id == parked.Id);
        finished.Status.Should().Be("completed");
        finished.WaitEventName.Should().BeNull();
    }
}
