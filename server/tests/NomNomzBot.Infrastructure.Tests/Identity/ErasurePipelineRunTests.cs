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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Platform.Pipeline.CoreActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// A pipeline run never writes an erased person back: not in its history row, not when it parks, not when it resumes.
/// A run of anybody else is left alone.
/// </summary>
public sealed partial class ErasurePipelineRunTests
{
    private const string PersonName = "Twitch Person";
    private const string KickName = "Kick Person";
    private const string Erase = "erase_person";
    private const string Pause = "wait_for_event"; // the engine only parks a run that holds this step
    private const string NameSomebody = "name_somebody";

    private static readonly Guid Pipeline = Guid.Parse("0192a000-0000-7000-8000-0000000f40a1");
    private static readonly Guid SecondChannel = Guid.Parse("0192a000-0000-7000-8000-0000000f40a2");
    private static readonly Guid ChildPipeline = Guid.Parse("0192a000-0000-7000-8000-0000000f40a3");

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_busy_run_writes_no_person_after_their_erasure(bool startedByOurId)
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        await SeedStepsAsync(people, SharedPlatformIdFixture.Channel, Erase, NameSomebody);
        PipelineRequest request = startedByOurId switch
        {
            true => RequestOf(people.TwitchPerson.ToString(), null, PersonName),
            false => TwitchRequest(),
        };

        PipelineExecutionResult result = await EngineOver(people).ExecuteAsync(request);

        result.Outcome.Should().Be(PipelineOutcome.PartiallyFailed);
        PipelineExecution row = await HistoryRowAsync(people);
        (row.TriggeredByUserId, row.ErrorMessage, row.StepLogsJson).Should().Be((null, null, null));
    }

    [Fact]
    public async Task A_run_of_somebody_else_keeps_its_person_and_parks_while_an_erasure_runs()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid kickPerson = await people.SeedKickPersonAsync();
        await SeedStepsAsync(people, SharedPlatformIdFixture.Channel, Erase, Pause);

        PipelineExecutionResult result = await EngineOver(people).ExecuteAsync(KickRequest());

        result.Outcome.Should().Be(PipelineOutcome.Suspended);
        PipelineExecution row = await HistoryRowAsync(people);
        row.TriggeredByUserId.Should().Be(kickPerson);
        row.StepLogsJson.Should().Contain(Erase);
        PipelineRunState waiting = (await WaitingRowsAsync(people)).Single();
        (waiting.Status, waiting.TriggeredByUserId, waiting.TriggeredByDisplayName)
            .Should()
            .Be(("suspended", kickPerson, KickName));
    }

    [Fact]
    public async Task A_run_does_not_park_after_the_erasure_of_its_person()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        await SeedStepsAsync(people, SharedPlatformIdFixture.Channel, Erase, Pause);

        PipelineExecutionResult result = await EngineOver(people).ExecuteAsync(TwitchRequest());

        result.Outcome.Should().Be(PipelineOutcome.Cancelled);
        (await WaitingRowsAsync(people)).Should().BeEmpty();
        (await HistoryRowAsync(people)).Status.Should().Be("cancelled");
    }

    [Theory]
    [InlineData(AuthEnums.Platform.Twitch, false)]
    [InlineData(AuthEnums.Platform.Kick, false)]
    [InlineData(AuthEnums.Platform.Kick, true)]
    public async Task A_waiting_run_is_stored_under_the_person_on_the_platform_of_the_run(
        string platform,
        bool namedByVariable
    )
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid kickPerson = await people.SeedKickPersonAsync();
        await SeedStepsAsync(people, SharedPlatformIdFixture.Channel, Pause);
        PipelineRequest request = namedByVariable switch
        {
            true => EventRequest(platform),
            false => RequestOf(SharedPlatformIdFixture.SharedId, platform, PersonName),
        };

        await EngineOver(people).ExecuteAsync(request);

        Guid expected = platform switch
        {
            AuthEnums.Platform.Kick => kickPerson,
            _ => people.TwitchPerson,
        };
        (await WaitingRowsAsync(people)).Single().TriggeredByUserId.Should().Be(expected);
        (await HistoryRowAsync(people)).TriggeredByUserId.Should().Be(expected);
    }

    [Fact]
    public async Task A_detached_run_of_an_event_knows_the_platform_of_its_person()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid kickPerson = await people.SeedKickPersonAsync();
        people.Db.Pipelines.Add(
            new()
            {
                Id = ChildPipeline,
                BroadcasterId = SharedPlatformIdFixture.Channel,
                Name = "child",
                IsEnabled = true,
            }
        );
        people.Db.PipelineSteps.AddRange(
            StepOf(
                SharedPlatformIdFixture.Channel,
                Pipeline,
                0,
                "run_pipeline",
                $$"""{"type":"run_pipeline","pipeline":"{{ChildPipeline}}","mode":"detached","wait":true}"""
            ),
            StepOf(SharedPlatformIdFixture.Channel, ChildPipeline, 0, Pause)
        );
        await people.Db.SaveChangesAsync();

        await EngineOver(people).ExecuteAsync(EventRequest(AuthEnums.Platform.Kick));

        PipelineRunState waiting = (await WaitingRowsAsync(people)).Single();
        (waiting.PipelineId, waiting.TriggeredByUserId).Should().Be((ChildPipeline, kickPerson));
    }

    [Fact]
    public async Task An_erasure_cancels_the_waiting_runs_of_the_person_in_every_channel()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid kickPerson = await people.SeedKickPersonAsync();
        await SeedStepsAsync(people, SharedPlatformIdFixture.Channel, Pause);
        await SeedStepsAsync(people, SecondChannel, Pause);
        PipelineEngine engine = EngineOver(people);
        await engine.ExecuteAsync(TwitchRequest());
        await engine.ExecuteAsync(TwitchRequest(SecondChannel));
        await engine.ExecuteAsync(KickRequest());

        await EraseAsync(people);

        List<PipelineRunState> rows = await WaitingRowsAsync(people);
        List<PipelineRunState> mine =
        [
            .. rows.Where(row => row.TriggeredByUserId == people.TwitchPerson),
        ];
        mine.Select(row => row.BroadcasterId)
            .Should()
            .BeEquivalentTo([SharedPlatformIdFixture.Channel, SecondChannel]);
        mine.Should()
            .AllSatisfy(row =>
            {
                (row.Status, row.TriggeredByDisplayName, row.VariablesJson)
                    .Should()
                    .Be(("cancelled", PersonTableEraser.ErasedDisplayName, "{}"));
                row.CompletedAt.Should().NotBeNull();
            });
        PipelineRunState theirs = rows.Single(row => row.TriggeredByUserId == kickPerson);
        (theirs.Status, theirs.TriggeredByDisplayName).Should().Be(("suspended", KickName));
        theirs.VariablesJson.Should().Contain(KickName);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_resume_that_overlaps_the_erasure_writes_nothing_back(bool pausesAgain)
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        string last = pausesAgain switch
        {
            true => Pause,
            false => NameSomebody,
        };
        await SeedStepsAsync(people, SharedPlatformIdFixture.Channel, Pause, Erase, last);
        PipelineEngine engine = EngineOver(people);
        PipelineExecutionResult parked = await engine.ExecuteAsync(TwitchRequest());

        PipelineExecutionResult resumed = await engine.ResumeAsync(
            parked.SuspendedRunStateId!.Value
        );

        resumed.Outcome.Should().Be(PipelineOutcome.Cancelled);
        await people.Db.SaveChangesAsync();
        PipelineRunState row = (await WaitingRowsAsync(people)).Single();
        (row.Status, row.TriggeredByDisplayName, row.VariablesJson, row.ResumedAt)
            .Should()
            .Be(("cancelled", PersonTableEraser.ErasedDisplayName, "{}", null));
    }

    [Fact]
    public async Task The_erasure_of_the_owner_leaves_a_waiting_timer_run_alone()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        await SeedStepsAsync(people, SharedPlatformIdFixture.Channel, Pause);
        PipelineEngine engine = EngineOver(people);
        // What TimerService sends: the Twitch id of the channel, and no platform.
        PipelineExecutionResult parked = await engine.ExecuteAsync(
            RequestOf(SharedPlatformIdFixture.SharedId, null, "channel")
        );

        await EraseAsync(people);

        PipelineRunState waiting = (await WaitingRowsAsync(people)).Single();
        (waiting.Status, waiting.TriggeredByUserId).Should().Be(("suspended", Guid.Empty));
        PipelineExecutionResult resumed = await engine.ResumeAsync(
            parked.SuspendedRunStateId!.Value
        );
        resumed.Outcome.Should().Be(PipelineOutcome.Completed);
    }

    private static PipelineRequest TwitchRequest(Guid? channel = null) =>
        RequestOf(SharedPlatformIdFixture.SharedId, AuthEnums.Platform.Twitch, PersonName, channel);

    private static PipelineRequest KickRequest() =>
        RequestOf(SharedPlatformIdFixture.SharedId, AuthEnums.Platform.Kick, KickName);

    private static PipelineRequest RequestOf(
        string triggeredBy,
        string? platform,
        string name,
        Guid? channel = null
    ) =>
        new()
        {
            BroadcasterId = channel ?? SharedPlatformIdFixture.Channel,
            PipelineId = Pipeline,
            TriggeredByUserId = triggeredBy,
            TriggeredByPlatform = platform,
            TriggeredByDisplayName = name,
            InitialVariables = new() { ["user"] = name },
        };

    /// <summary>What an event response sends: the platform stands only in the variables.</summary>
    private static PipelineRequest EventRequest(string platform) =>
        new()
        {
            BroadcasterId = SharedPlatformIdFixture.Channel,
            PipelineId = Pipeline,
            TriggeredByUserId = SharedPlatformIdFixture.SharedId,
            TriggeredByDisplayName = KickName,
            InitialVariables = new() { ["user.provider"] = platform },
        };

    private static async Task SeedStepsAsync(
        SharedPlatformIdFixture people,
        Guid channel,
        params string[] actions
    )
    {
        people.Db.PipelineSteps.AddRange(
            actions.Select((action, order) => StepOf(channel, Pipeline, order, action))
        );
        await people.Db.SaveChangesAsync();
    }

    private static PipelineStep StepOf(
        Guid channel,
        Guid pipeline,
        int order,
        string action,
        string? config = null
    ) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            PipelineId = pipeline,
            BroadcasterId = channel,
            Order = order,
            ActionType = action,
            ConfigJson = config ?? $$"""{"type":"{{action}}"}""",
            IsEnabled = true,
        };

    private static PipelineEngine EngineOver(SharedPlatformIdFixture people)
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
            .Returns(call => call.ArgAt<string>(0));
        List<ICommandAction> actions =
        [
            new Step(Pause, () => Task.FromResult(ActionResult.Suspend())),
            new Step(
                NameSomebody,
                () => Task.FromResult(ActionResult.Failure($"{PersonName} was not found"))
            ),
            new Step(
                Erase,
                async () =>
                {
                    await EraseAsync(people);
                    return ActionResult.Success();
                }
            ),
        ];
        PipelineEngine engine = new(
            people.Db,
            registry,
            actions,
            [],
            resolver,
            NullLogger<PipelineEngine>.Instance,
            TimeProvider.System
        );
        IServiceProvider services = Substitute.For<IServiceProvider>();
        services.GetService(typeof(IPipelineEngine)).Returns(engine);
        actions.Add(
            new RunPipelineAction(
                services,
                people.Db,
                new DetachedWork(NullLogger<DetachedWork>.Instance)
            )
        );
        return engine;
    }

    private static Task EraseAsync(SharedPlatformIdFixture people) =>
        EraseAsync(people, TimeProvider.System);

    private static async Task EraseAsync(
        SharedPlatformIdFixture people,
        TimeProvider clock,
        params IPersonLiveWork[] liveWork
    )
    {
        Result<ErasureRequestDto> erased = await people
            .Erasure(clock, liveWork)
            .RequestErasureAsync(new(people.TwitchPerson, null, "self_service", "deployment"));
        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
    }

    private static Task<PipelineExecution> HistoryRowAsync(SharedPlatformIdFixture people) =>
        people.Db.PipelineExecutions.IgnoreQueryFilters().AsNoTracking().SingleAsync();

    private static Task<List<PipelineRunState>> WaitingRowsAsync(SharedPlatformIdFixture people) =>
        people.Db.PipelineRunStates.IgnoreQueryFilters().AsNoTracking().ToListAsync();

    /// <summary>One step of a run that does what the test says.</summary>
    private sealed class Step(string type, Func<Task<ActionResult>> run) : ICommandAction
    {
        public string ActionType => type;
        public LocalizedText Category => new("pipeline.category.test_fixture");
        public LocalizedText Description => new("pipeline.test_fixture.description");

        public Task<ActionResult> ExecuteAsync(
            PipelineExecutionContext ctx,
            ActionDefinition action
        ) => run();
    }
}
