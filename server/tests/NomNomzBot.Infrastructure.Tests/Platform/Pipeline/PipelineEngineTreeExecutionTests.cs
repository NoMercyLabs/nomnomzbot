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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Platform.Pipeline.CoreActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Platform.Pipeline;

/// <summary>
/// S-PIPE-TREE-c: <see cref="PipelineEngine"/> executing the DB-loaded PipelineStep TREE
/// (BlockKind/ParentStepId/Branch, condition-tree via PipelineStepCondition.ParentConditionId/GroupOp)
/// rather than a flat step list — pipeline-control-flow.md D1-D6, pipeline-tree-and-editor.md §1-2.
/// Runs on a real SQLite context (<see cref="PipelineTreeExecutionTestDbContext"/>): the engine's
/// retention sweep uses <c>ExecuteDeleteAsync</c>, unsupported on EF InMemory.
/// </summary>
public sealed class PipelineEngineTreeExecutionTests
{
    private static readonly Guid TestChannel = Guid.Parse("0192a000-0000-7000-8000-0000000000e1");

    // ─── Test doubles ─────────────────────────────────────────────────────────

    /// <summary>Records every invocation's loop bindings so a test can assert exact iteration order —
    /// state the test observes, not "no exception".</summary>
    private sealed class RecordingLoopAction : ICommandAction
    {
        public string ActionType => "record_loop";
        public LocalizedText Category => new("pipeline.category.test_fixture");
        public LocalizedText Description => new("pipeline.test_fixture.description");
        public List<(string Index, string Item, string PreviousItem)> Invocations { get; } = [];

        public Task<ActionResult> ExecuteAsync(
            PipelineExecutionContext ctx,
            ActionDefinition action
        )
        {
            Invocations.Add(
                (
                    ctx.Variables.GetValueOrDefault("loop.index", ""),
                    ctx.Variables.GetValueOrDefault("loop.item", ""),
                    ctx.Variables.GetValueOrDefault("loop.previous_item", "")
                )
            );
            return Task.FromResult(ActionResult.Success());
        }
    }

    /// <summary>
    /// A hang detector for the fire-and-forget detached steps, not a timing assertion: nothing here is
    /// expected to take measurable time, and a slow machine must never turn into a red build. The two
    /// tests below used to sleep 50ms and hope, which lost that bet under full-suite load.
    /// </summary>
    private static readonly TimeSpan DetachedHangTimeout = TimeSpan.FromSeconds(30);

    private sealed class AlwaysFailAction : ICommandAction
    {
        public string ActionType => "always_fail";

        public LocalizedText Category => new("pipeline.category.test_fixture");
        public LocalizedText Description => new("pipeline.test_fixture.description");

        private readonly TaskCompletionSource _ran = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        /// <summary>Completes the first time this action runs — see <see cref="CountingAction.Ran"/>.</summary>
        public Task Ran => _ran.Task;

        public Task<ActionResult> ExecuteAsync(
            PipelineExecutionContext ctx,
            ActionDefinition action
        )
        {
            _ran.TrySetResult();
            return Task.FromResult(ActionResult.Failure("boom"));
        }
    }

    /// <summary>Fires <c>ctx.ShouldBreakLoop</c> only when <c>{{loop.index}}</c> equals the action's
    /// <c>"target"</c> config value — lets a test drive a break mid-loop without needing the (stubbed)
    /// template resolver to do real substitution.</summary>
    private sealed class ConditionalBreakAction : ICommandAction
    {
        public string ActionType => "break_at_index";

        public LocalizedText Category => new("pipeline.category.test_fixture");
        public LocalizedText Description => new("pipeline.test_fixture.description");

        public Task<ActionResult> ExecuteAsync(
            PipelineExecutionContext ctx,
            ActionDefinition action
        )
        {
            if (ctx.Variables.GetValueOrDefault("loop.index") == action.GetString("target"))
                ctx.ShouldBreakLoop = true;
            return Task.FromResult(ActionResult.Success());
        }
    }

    /// <summary>Fires <c>ctx.ShouldContinueLoop</c> only when <c>{{loop.index}}</c> equals the action's
    /// <c>"target"</c> config value — same rationale as <see cref="ConditionalBreakAction"/>.</summary>
    private sealed class ConditionalContinueAction : ICommandAction
    {
        public string ActionType => "continue_at_index";

        public LocalizedText Category => new("pipeline.category.test_fixture");
        public LocalizedText Description => new("pipeline.test_fixture.description");

        public Task<ActionResult> ExecuteAsync(
            PipelineExecutionContext ctx,
            ActionDefinition action
        )
        {
            if (ctx.Variables.GetValueOrDefault("loop.index") == action.GetString("target"))
                ctx.ShouldContinueLoop = true;
            return Task.FromResult(ActionResult.Success());
        }
    }

    /// <summary>Records how many times it ran — used to prove an outer loop kept iterating (or a
    /// step after a loop ran), independent of any inner loop's own <c>loop.*</c> bindings.</summary>
    private sealed class CountingAction : ICommandAction
    {
        public required string ActionType { get; init; }
        public LocalizedText Category => new("pipeline.category.test_fixture");
        public LocalizedText Description => new("pipeline.test_fixture.description");
        public int Count { get; private set; }

        private readonly TaskCompletionSource _ran = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        /// <summary>
        /// Completes the first time this action runs. Detached (fire-and-forget) steps are not awaited
        /// by the walk, so a test that asserts one ran has to wait for SOMETHING — and a fixed
        /// <c>Task.Delay</c> is a bet on machine speed that a loaded full-suite run loses. Awaiting this
        /// waits for the actual execution instead.
        /// </summary>
        public Task Ran => _ran.Task;

        public Task<ActionResult> ExecuteAsync(
            PipelineExecutionContext ctx,
            ActionDefinition action
        )
        {
            Count++;
            _ran.TrySetResult();
            return Task.FromResult(ActionResult.Success());
        }
    }

    /// <summary>Records the value of one named Run-scope variable each time it runs — used to prove
    /// what a callee actually saw (an arg) or what a caller actually saw after a sub-pipeline call
    /// (<c>{{call.result}}</c>), the state itself rather than "no exception".</summary>
    private sealed class RecordingValueAction : ICommandAction
    {
        public required string ActionType { get; init; }
        public LocalizedText Category => new("pipeline.category.test_fixture");
        public LocalizedText Description => new("pipeline.test_fixture.description");
        public required string VariableKey { get; init; }
        public List<string> Seen { get; } = [];

        public Task<ActionResult> ExecuteAsync(
            PipelineExecutionContext ctx,
            ActionDefinition action
        )
        {
            Seen.Add(ctx.Variables.GetValueOrDefault(VariableKey, "<missing>"));
            return Task.FromResult(ActionResult.Success());
        }
    }

    private static PipelineEngine CreateEngine(
        PipelineTreeExecutionTestDbContext db,
        IEnumerable<ICommandAction> extraActions,
        Func<double>? randomSource = null,
        ITemplateResolver? resolverOverride = null,
        IRoleResolver? roles = null
    )
    {
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.Get(Arg.Any<Guid>()).Returns((ChannelContext?)null);

        ITemplateResolver resolver = resolverOverride ?? Substitute.For<ITemplateResolver>();
        if (resolverOverride is null)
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
            new BreakAction(),
            new ContinueAction(),
            .. extraActions,
        ];
        ICommandCondition[] conditions =
        [
            new UserRoleCondition(),
            new ComparisonCondition(resolver),
        ];

        PipelineEngine engine = new(
            db,
            registry,
            actions,
            conditions,
            resolver,
            NullLogger<PipelineEngine>.Instance,
            TimeProvider.System,
            sanctions: null,
            randomSource,
            roles: roles
        );

        // `actions` is the SAME list instance the engine holds a reference to (never copied in the
        // constructor), so it's safe to append these two after construction. RunPipelineAction takes
        // IServiceProvider (never IPipelineEngine directly — see its own doc comment on the real DI
        // circularity that would create); stub it to hand back this very engine.
        IServiceProvider serviceProvider = Substitute.For<IServiceProvider>();
        serviceProvider.GetService(typeof(IPipelineEngine)).Returns(engine);
        actions.Add(
            new RunPipelineAction(
                serviceProvider,
                db,
                new DetachedWork(NullLogger<DetachedWork>.Instance)
            )
        );
        actions.Add(new ReturnValueAction());

        return engine;
    }

    private static PipelineRequest BuildRequest(
        Guid pipelineId,
        Dictionary<string, string>? initialVariables = null
    ) =>
        new()
        {
            BroadcasterId = TestChannel,
            PipelineId = pipelineId,
            TriggeredByUserId = "user1",
            TriggeredByDisplayName = "TestUser",
            MessageId = "msg1",
            RawMessage = "",
            InitialVariables = initialVariables ?? [],
        };

    // ─── Row builders ─────────────────────────────────────────────────────────

    private static PipelineStep NewStep(
        Guid pipelineId,
        Guid? parentStepId,
        string? branch,
        string? blockKind,
        string? blockConfigJson,
        int order,
        string actionType = "noop",
        string configJson = """{"type":"noop"}"""
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            PipelineId = pipelineId,
            BroadcasterId = TestChannel,
            ParentStepId = parentStepId,
            Branch = branch,
            BlockKind = blockKind,
            BlockConfigJson = blockConfigJson,
            Order = order,
            ActionType = actionType,
            ConfigJson = configJson,
            IsEnabled = true,
        };

    private static PipelineStep NewLeaf(
        Guid pipelineId,
        Guid? parentStepId,
        string? branch,
        int order,
        string actionType,
        string configJson
    ) =>
        NewStep(
            pipelineId,
            parentStepId,
            branch,
            blockKind: null,
            blockConfigJson: null,
            order,
            actionType,
            configJson
        );

    /// <summary>A minimal owned <see cref="NomNomzBot.Domain.Commands.Entities.Pipeline"/> row —
    /// <c>run_pipeline</c>'s tenant-scoping check (S-PIPE-TREE-d2) looks this up by id + BroadcasterId
    /// before ever loading the target's steps.</summary>
    private static NomNomzBot.Domain.Commands.Entities.Pipeline NewPipelineRow(
        Guid id,
        Guid broadcasterId,
        string name = "callee",
        IReadOnlyList<string>? parameterNames = null
    ) =>
        new()
        {
            Id = id,
            BroadcasterId = broadcasterId,
            Name = name,
            TriggerKind = "manual",
            ParameterNamesJson = (parameterNames is null) switch
            {
                true => null,
                false => System.Text.Json.JsonSerializer.Serialize(parameterNames),
            },
        };

    private static PipelineStepCondition NewLeafCondition(
        Guid stepId,
        Guid? parentConditionId,
        int order,
        bool desiredResult,
        bool negate = false
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            PipelineStepId = stepId,
            BroadcasterId = TestChannel,
            ParentConditionId = parentConditionId,
            GroupOp = null,
            ConditionType = "comparison",
            Operator = "eq",
            LeftOperand = "1",
            RightOperand = desiredResult ? "1" : "2",
            Negate = negate,
            Order = order,
        };

    private static PipelineStepCondition NewGroup(
        Guid stepId,
        Guid? parentConditionId,
        string groupOp,
        int order,
        bool negate = false
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            PipelineStepId = stepId,
            BroadcasterId = TestChannel,
            ParentConditionId = parentConditionId,
            GroupOp = groupOp,
            ConditionType = "",
            Negate = negate,
            Order = order,
        };

    // ─── (A and B) or (C and not D) truth table ────────────────────────────────

    [Theory]
    [InlineData(true, true, false, false, true)] // A&&B
    [InlineData(false, false, true, false, true)] // C&&!D
    [InlineData(false, false, true, true, false)] // C&&D -> C&&!D fails
    [InlineData(true, false, false, false, false)] // A&&!B fails, C false
    [InlineData(false, false, false, false, false)] // everything false
    [InlineData(true, true, true, true, true)] // A&&B true regardless of C/D
    public async Task IfBlock_ConditionTree_RunsCorrectArmForFullTruthTable(
        bool a,
        bool b,
        bool c,
        bool d,
        bool expected
    )
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep ifStep = NewStep(
            pipelineId,
            parentStepId: null,
            branch: null,
            blockKind: "if",
            blockConfigJson: "{}",
            order: 0
        );
        PipelineStep thenLeaf = NewLeaf(
            pipelineId,
            ifStep.Id,
            "then",
            0,
            "set_variable",
            """{"type":"set_variable","name":"branch","value":"then"}"""
        );
        PipelineStep elseLeaf = NewLeaf(
            pipelineId,
            ifStep.Id,
            "else",
            0,
            "set_variable",
            """{"type":"set_variable","name":"branch","value":"else"}"""
        );

        // root: OR( AND(A,B), AND(C, NOT D) )
        PipelineStepCondition root = NewGroup(ifStep.Id, null, "or", 0);
        PipelineStepCondition andAB = NewGroup(ifStep.Id, root.Id, "and", 0);
        PipelineStepCondition leafA = NewLeafCondition(ifStep.Id, andAB.Id, 0, a);
        PipelineStepCondition leafB = NewLeafCondition(ifStep.Id, andAB.Id, 1, b);
        PipelineStepCondition andCNotD = NewGroup(ifStep.Id, root.Id, "and", 1);
        PipelineStepCondition leafC = NewLeafCondition(ifStep.Id, andCNotD.Id, 0, c);
        PipelineStepCondition leafD = NewLeafCondition(ifStep.Id, andCNotD.Id, 1, d, negate: true);

        db.PipelineSteps.AddRange(ifStep, thenLeaf, elseLeaf);
        db.PipelineStepConditions.AddRange(root, andAB, leafA, leafB, andCNotD, leafC, leafD);
        await db.SaveChangesAsync();

        PipelineEngine engine = CreateEngine(db, []);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        result.StepsExecuted.Should().Be(1);
        result.StepLogs.Should().ContainSingle();
        result.StepLogs[0].Output.Should().Be($"branch={(expected ? "then" : "else")}");
    }

    // ─── PE-03: a check made in the editor (any/all over rules) ─────────────

    private static object Rule(bool answer) =>
        new
        {
            type = "comparison",
            left = "1",
            @operator = "eq",
            right = answer ? "1" : "2",
        };

    private static async Task<string?> RunIfWithCheckAsync(ConditionDefinition? check)
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();
        PipelineStep ifStep = NewStep(pipelineId, null, null, "if", "{}", 0);
        PipelineStep yesLeaf = NewLeaf(
            pipelineId,
            ifStep.Id,
            "then",
            0,
            "set_variable",
            """{"type":"set_variable","name":"lane","value":"yes"}"""
        );
        PipelineStep noLeaf = NewLeaf(
            pipelineId,
            ifStep.Id,
            "else",
            0,
            "set_variable",
            """{"type":"set_variable","name":"lane","value":"no"}"""
        );
        db.PipelineSteps.AddRange(ifStep, yesLeaf, noLeaf);
        if (check is not null)
            db.PipelineStepConditions.Add(
                PipelineConditionRows.ToRow(check, ifStep.Id, TestChannel)
            );
        await db.SaveChangesAsync();

        PipelineExecutionResult result = await CreateEngine(db, [])
            .ExecuteAsync(BuildRequest(pipelineId));
        return result.StepLogs.SingleOrDefault()?.Output;
    }

    private static ConditionDefinition Check(string match, params bool[] answers) =>
        System.Text.Json.JsonSerializer.Deserialize<ConditionDefinition>(
            System.Text.Json.JsonSerializer.Serialize(
                new
                {
                    type = "group",
                    match,
                    rules = answers.Select(Rule).ToArray(),
                }
            )
        ) ?? throw new InvalidOperationException("The check did not parse.");

    [Theory]
    [InlineData("any", true, true, "yes")]
    [InlineData("any", true, false, "yes")]
    [InlineData("any", false, true, "yes")]
    [InlineData("any", false, false, "no")]
    [InlineData("all", true, true, "yes")]
    [InlineData("all", true, false, "no")]
    [InlineData("all", false, true, "no")]
    [InlineData("all", false, false, "no")]
    public async Task IfBlock_SavedCheckGroup_TakesTheRightLaneForEveryAnswer(
        string match,
        bool first,
        bool second,
        string expectedLane
    )
    {
        string? output = await RunIfWithCheckAsync(Check(match, first, second));

        output.Should().Be($"lane={expectedLane}");
    }

    [Fact]
    public async Task IfBlock_OldEmptyCheck_StillGoesYes()
    {
        string? output = await RunIfWithCheckAsync(check: null);

        output.Should().Be("lane=yes");
    }

    // ─── 3-levels-deep nesting: only the innermost matching arm runs ──────────

    [Fact]
    public async Task NestedIfBlocks_ThreeLevelsDeep_RunsOnlyInnermostArm_SiblingsNeverRun()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        List<PipelineStep> steps = [];
        List<PipelineStepCondition> conditions = [];

        PipelineStep BuildTrueIf(Guid? parentStepId, string? branch, int order)
        {
            PipelineStep ifStep = NewStep(pipelineId, parentStepId, branch, "if", "{}", order);
            PipelineStepCondition leaf = NewLeafCondition(ifStep.Id, null, 0, desiredResult: true);
            steps.Add(ifStep);
            conditions.Add(leaf);
            return ifStep;
        }

        PipelineStep level1 = BuildTrueIf(null, null, 0);
        PipelineStep level2 = BuildTrueIf(level1.Id, "then", 0);
        PipelineStep level3 = BuildTrueIf(level2.Id, "then", 0);

        PipelineStep innermostThen = NewLeaf(
            pipelineId,
            level3.Id,
            "then",
            0,
            "set_variable",
            """{"type":"set_variable","name":"marker","value":"innermost"}"""
        );
        // A sibling "else" leaf at EVERY level — must never execute.
        PipelineStep else1 = NewLeaf(
            pipelineId,
            level1.Id,
            "else",
            0,
            "set_variable",
            """{"type":"set_variable","name":"marker","value":"else1"}"""
        );
        PipelineStep else2 = NewLeaf(
            pipelineId,
            level2.Id,
            "else",
            0,
            "set_variable",
            """{"type":"set_variable","name":"marker","value":"else2"}"""
        );
        PipelineStep else3 = NewLeaf(
            pipelineId,
            level3.Id,
            "else",
            0,
            "set_variable",
            """{"type":"set_variable","name":"marker","value":"else3"}"""
        );

        db.PipelineSteps.AddRange([.. steps, innermostThen, else1, else2, else3]);
        db.PipelineStepConditions.AddRange(conditions);
        await db.SaveChangesAsync();

        PipelineEngine engine = CreateEngine(db, []);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        result.StepsExecuted.Should().Be(1);
        result.StepLogs.Should().ContainSingle();
        result.StepLogs[0].Output.Should().Be("marker=innermost");
    }

    [Fact]
    public async Task Steps_of_a_pipeline_owned_by_another_channel_never_run()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();
        Guid otherChannel = Guid.Parse("0192a000-0000-7000-8000-0000000000e2");
        PipelineStep foreign = NewLeaf(
            pipelineId,
            null,
            null,
            0,
            "set_variable",
            """{"type":"set_variable","name":"marker","value":"foreign"}"""
        );
        foreign.BroadcasterId = otherChannel;
        db.PipelineSteps.Add(foreign);
        await db.SaveChangesAsync();

        PipelineEngine engine = CreateEngine(db, []);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        result.StepsExecuted.Should().Be(0);
        result.StepLogs.Should().BeEmpty();
    }

    // ─── switch / switch_case ───────────────────────────────────────────────

    [Fact]
    public async Task Switch_RunsExactlyOneMatchingCase()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep switchStep = NewStep(pipelineId, null, null, "switch", """{"value":"b"}""", 0);
        PipelineStep caseA = NewStep(
            pipelineId,
            switchStep.Id,
            null,
            "switch_case",
            """{"match":"a"}""",
            0
        );
        PipelineStep caseB = NewStep(
            pipelineId,
            switchStep.Id,
            null,
            "switch_case",
            """{"match":"b"}""",
            1
        );
        PipelineStep caseC = NewStep(
            pipelineId,
            switchStep.Id,
            null,
            "switch_case",
            """{"match":"c"}""",
            2
        );
        PipelineStep defaultCase = NewStep(
            pipelineId,
            switchStep.Id,
            null,
            "switch_case",
            """{"is_default":true}""",
            3
        );

        PipelineStep leafA = NewLeaf(
            pipelineId,
            caseA.Id,
            null,
            0,
            "set_variable",
            """{"type":"set_variable","name":"marker","value":"a"}"""
        );
        PipelineStep leafB = NewLeaf(
            pipelineId,
            caseB.Id,
            null,
            0,
            "set_variable",
            """{"type":"set_variable","name":"marker","value":"b"}"""
        );
        PipelineStep leafC = NewLeaf(
            pipelineId,
            caseC.Id,
            null,
            0,
            "set_variable",
            """{"type":"set_variable","name":"marker","value":"c"}"""
        );
        PipelineStep leafDefault = NewLeaf(
            pipelineId,
            defaultCase.Id,
            null,
            0,
            "set_variable",
            """{"type":"set_variable","name":"marker","value":"default"}"""
        );

        db.PipelineSteps.AddRange(
            switchStep,
            caseA,
            caseB,
            caseC,
            defaultCase,
            leafA,
            leafB,
            leafC,
            leafDefault
        );
        await db.SaveChangesAsync();

        PipelineEngine engine = CreateEngine(db, []);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        result.StepsExecuted.Should().Be(1);
        result.StepLogs.Should().ContainSingle();
        result.StepLogs[0].Output.Should().Be("marker=b");
    }

    [Fact]
    public async Task Switch_NoCaseMatches_RunsDefault()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep switchStep = NewStep(
            pipelineId,
            null,
            null,
            "switch",
            """{"value":"zzz"}""",
            0
        );
        PipelineStep caseA = NewStep(
            pipelineId,
            switchStep.Id,
            null,
            "switch_case",
            """{"match":"a"}""",
            0
        );
        PipelineStep defaultCase = NewStep(
            pipelineId,
            switchStep.Id,
            null,
            "switch_case",
            """{"is_default":true}""",
            1
        );
        PipelineStep leafA = NewLeaf(
            pipelineId,
            caseA.Id,
            null,
            0,
            "set_variable",
            """{"type":"set_variable","name":"marker","value":"a"}"""
        );
        PipelineStep leafDefault = NewLeaf(
            pipelineId,
            defaultCase.Id,
            null,
            0,
            "set_variable",
            """{"type":"set_variable","name":"marker","value":"default"}"""
        );

        db.PipelineSteps.AddRange(switchStep, caseA, defaultCase, leafA, leafDefault);
        await db.SaveChangesAsync();

        PipelineEngine engine = CreateEngine(db, []);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        result.StepLogs.Should().ContainSingle();
        result.StepLogs[0].Output.Should().Be("marker=default");
    }

    // ─── random_branch weighted selection (seeded — deterministic) ────────────

    [Fact]
    public async Task RandomBranch_WeightedCases_SelectsByWeightWithinTolerance()
    {
        // Weights 1/1/2 -> case Z (weight 2 of total 4) should be picked ~50% of the time.
        // A fixed-seed PRNG keeps this deterministic across runs (repo forbids nondeterminism in tests).
        Random seeded = new(1234);
        Dictionary<string, int> tally = new()
        {
            ["x"] = 0,
            ["y"] = 0,
            ["z"] = 0,
        };
        const int Runs = 300;

        for (int i = 0; i < Runs; i++)
        {
            using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
            Guid pipelineId = Guid.NewGuid();

            PipelineStep randomStep = NewStep(pipelineId, null, null, "random_branch", "{}", 0);
            PipelineStep caseX = NewStep(
                pipelineId,
                randomStep.Id,
                null,
                "random_case",
                """{"weight":1}""",
                0
            );
            PipelineStep caseY = NewStep(
                pipelineId,
                randomStep.Id,
                null,
                "random_case",
                """{"weight":1}""",
                1
            );
            PipelineStep caseZ = NewStep(
                pipelineId,
                randomStep.Id,
                null,
                "random_case",
                """{"weight":2}""",
                2
            );
            PipelineStep leafX = NewLeaf(
                pipelineId,
                caseX.Id,
                null,
                0,
                "set_variable",
                """{"type":"set_variable","name":"marker","value":"x"}"""
            );
            PipelineStep leafY = NewLeaf(
                pipelineId,
                caseY.Id,
                null,
                0,
                "set_variable",
                """{"type":"set_variable","name":"marker","value":"y"}"""
            );
            PipelineStep leafZ = NewLeaf(
                pipelineId,
                caseZ.Id,
                null,
                0,
                "set_variable",
                """{"type":"set_variable","name":"marker","value":"z"}"""
            );

            db.PipelineSteps.AddRange(randomStep, caseX, caseY, caseZ, leafX, leafY, leafZ);
            await db.SaveChangesAsync();

            PipelineEngine engine = CreateEngine(db, [], randomSource: seeded.NextDouble);
            PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

            string picked = result.StepLogs[0].Output!["marker=".Length..];
            tally[picked]++;
        }

        // Weight 2/4 = 50% expected for Z; allow generous tolerance for a 300-sample PRNG draw.
        double zFraction = tally["z"] / (double)Runs;
        zFraction.Should().BeInRange(0.35, 0.65);
        tally["x"].Should().BeGreaterThan(0);
        tally["y"].Should().BeGreaterThan(0);
    }

    // ─── loop: repeat / foreach ─────────────────────────────────────────────

    [Fact]
    public async Task Loop_Repeat_RunsChildrenExactlyNTimes()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep loopStep = NewStep(
            pipelineId,
            null,
            null,
            "loop",
            """{"mode":"repeat","count":5}""",
            0
        );
        PipelineStep leaf = NewLeaf(
            pipelineId,
            loopStep.Id,
            null,
            0,
            "record_loop",
            "{\"type\":\"record_loop\"}"
        );

        db.PipelineSteps.AddRange(loopStep, leaf);
        await db.SaveChangesAsync();

        RecordingLoopAction recorder = new();
        PipelineEngine engine = CreateEngine(db, [recorder]);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        result.Outcome.Should().Be(PipelineOutcome.Completed);
        result.StepsExecuted.Should().Be(5);
        recorder.Invocations.Should().HaveCount(5);
        recorder.Invocations.Select(i => i.Index).Should().Equal("0", "1", "2", "3", "4");
    }

    [Fact]
    public async Task Loop_ForEach_IteratesListBindingItemAndPreviousItem()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep loopStep = NewStep(
            pipelineId,
            null,
            null,
            "loop",
            """{"mode":"foreach","list_var":"items"}""",
            0
        );
        PipelineStep leaf = NewLeaf(
            pipelineId,
            loopStep.Id,
            null,
            0,
            "record_loop",
            "{\"type\":\"record_loop\"}"
        );

        db.PipelineSteps.AddRange(loopStep, leaf);
        await db.SaveChangesAsync();

        RecordingLoopAction recorder = new();
        PipelineEngine engine = CreateEngine(db, [recorder]);
        PipelineExecutionResult result = await engine.ExecuteAsync(
            BuildRequest(pipelineId, new() { ["items"] = "x, y, z" })
        );

        result.StepsExecuted.Should().Be(3);
        recorder.Invocations.Select(i => i.Item).Should().Equal("x", "y", "z");
        recorder.Invocations.Select(i => i.Index).Should().Equal("0", "1", "2");
        recorder.Invocations.Select(i => i.PreviousItem).Should().Equal("", "x", "y");
    }

    // ─── runaway loop guard ─────────────────────────────────────────────────

    [Fact]
    public async Task Loop_RunawayWhileTrue_StopsAtCapWithRecordedReason()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        // while(true) with a tight per-block cap — proves the guard trips well before the engine's
        // 1000-iteration hard ceiling, and does so without hanging the test (a live-stream safety
        // property: a runaway loop must never wedge the bot mid-stream).
        PipelineStep loopStep = NewStep(
            pipelineId,
            null,
            null,
            "loop",
            """{"mode":"while","max_iterations":20}""",
            0
        );
        PipelineStepCondition alwaysTrue = NewLeafCondition(
            loopStep.Id,
            null,
            0,
            desiredResult: true
        );
        PipelineStep leaf = NewLeaf(
            pipelineId,
            loopStep.Id,
            null,
            0,
            "record_loop",
            "{\"type\":\"record_loop\"}"
        );

        db.PipelineSteps.AddRange(loopStep, leaf);
        db.PipelineStepConditions.Add(alwaysTrue);
        await db.SaveChangesAsync();

        RecordingLoopAction recorder = new();
        PipelineEngine engine = CreateEngine(db, [recorder]);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        result.Outcome.Should().Be(PipelineOutcome.AbortedBudget);
        result.ErrorMessage.Should().Be("loop_iteration_cap_exceeded");
        recorder
            .Invocations.Should()
            .HaveCount(20, "the loop must stop exactly at its cap, not hang");
    }

    // ─── try / catch ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Try_FailingChildInsideTry_IsCaughtAndRunContinues()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep tryStep = NewStep(pipelineId, null, null, "try", "{}", 0);
        PipelineStep failingBody = NewLeaf(
            pipelineId,
            tryStep.Id,
            "then",
            0,
            "always_fail",
            """{"type":"always_fail"}"""
        );
        PipelineStep catchLeaf = NewLeaf(
            pipelineId,
            tryStep.Id,
            "else",
            0,
            "set_variable",
            """{"type":"set_variable","name":"marker","value":"caught"}"""
        );
        // A step after the try block must still run — the failure never aborted the whole run.
        PipelineStep afterTry = NewLeaf(
            pipelineId,
            null,
            null,
            1,
            "set_variable",
            """{"type":"set_variable","name":"marker","value":"after"}"""
        );

        db.PipelineSteps.AddRange(tryStep, failingBody, catchLeaf, afterTry);
        await db.SaveChangesAsync();

        PipelineEngine engine = CreateEngine(db, [new AlwaysFailAction()]);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        result.Outcome.Should().Be(PipelineOutcome.Completed);
        result.StepLogs.Should().HaveCount(3);
        result.StepLogs[0].Succeeded.Should().BeFalse();
        result.StepLogs[1].Output.Should().Be("marker=caught");
        result.StepLogs[2].Output.Should().Be("marker=after");
    }

    [Fact]
    public async Task SameFailure_OutsideTry_AbortsTheRun()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep failing = NewLeaf(
            pipelineId,
            null,
            null,
            0,
            "always_fail",
            """{"type":"always_fail"}"""
        );
        PipelineStep afterFailure = NewLeaf(
            pipelineId,
            null,
            null,
            1,
            "set_variable",
            """{"type":"set_variable","name":"marker","value":"never"}"""
        );

        db.PipelineSteps.AddRange(failing, afterFailure);
        await db.SaveChangesAsync();

        PipelineEngine engine = CreateEngine(db, [new AlwaysFailAction()]);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        result.Outcome.Should().Be(PipelineOutcome.PartiallyFailed);
        result
            .StepLogs.Should()
            .ContainSingle("the run breaks after the failing step, never reaching the second");
    }

    [Fact]
    public async Task Try_RunViaPipelineIdOmitted_LosesCatchSemantics_UnlikeTheTreeCapablePath()
    {
        // Pins the fast/simple-execution-path-vs-tree-engine divergence (owner punch list 2026-09-08
        // §1): a caller that hands the engine only PipelineJson (no PipelineId) — the shape
        // ChatMessageHandler/TimerService/RewardRedeemedHandler used to send before this fix — can never
        // reach LoadStepRowsAsync, so ExecuteAsync falls back to ParseJson + RunStepsAsync (the flat
        // path). That path has no BlockKind dispatch at all: it walks PipelineGraphBuilder's own wire
        // shape as a flat list of leaves, so a try block's "then"/"else" children both run unconditionally
        // in document order instead of being gated by success/failure — the exact same persisted pipeline
        // that the tree-capable path (BuildRequest, which always sets PipelineId — see
        // Try_FailingChildInsideTry_IsCaughtAndRunContinues) catches and continues past cleanly.
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep tryStep = NewStep(pipelineId, null, null, "try", "{}", 0);
        PipelineStep failingBody = NewLeaf(
            pipelineId,
            tryStep.Id,
            "then",
            0,
            "always_fail",
            """{"type":"always_fail"}"""
        );
        PipelineStep catchLeaf = NewLeaf(
            pipelineId,
            tryStep.Id,
            "else",
            0,
            "set_variable",
            """{"type":"set_variable","name":"marker","value":"caught"}"""
        );
        PipelineStep afterTry = NewLeaf(
            pipelineId,
            null,
            null,
            1,
            "set_variable",
            """{"type":"set_variable","name":"marker","value":"after"}"""
        );

        List<PipelineStep> steps = [tryStep, failingBody, catchLeaf, afterTry];
        db.PipelineSteps.AddRange(steps);
        await db.SaveChangesAsync();

        // The tree-capable path: PipelineId set, engine loads the live rows and dispatches the try block
        // through ExecuteTryAsync — the catch arm runs, the run completes.
        PipelineEngine treeEngine = CreateEngine(db, [new AlwaysFailAction()]);
        PipelineExecutionResult treeResult = await treeEngine.ExecuteAsync(
            BuildRequest(pipelineId)
        );
        treeResult.Outcome.Should().Be(PipelineOutcome.Completed);

        // The exact same persisted pipeline, dispatched the way a caller that omits PipelineId sends it
        // (PipelineJson only — built by the SAME PipelineGraphBuilder every real caller uses for its
        // graph cache). Without PipelineId the engine cannot load the rows, so it falls back to the flat
        // JSON path and never reaches ExecuteTryAsync at all.
        string graphJson = NomNomzBot.Infrastructure.Commands.PipelineGraphBuilder.BuildGraphJson(
            steps
        );
        PipelineEngine flatEngine = CreateEngine(db, [new AlwaysFailAction()]);
        PipelineExecutionResult flatResult = await flatEngine.ExecuteAsync(
            new PipelineRequest
            {
                BroadcasterId = TestChannel,
                PipelineId = null,
                PipelineJson = graphJson,
                TriggeredByUserId = "user1",
                TriggeredByDisplayName = "TestUser",
                MessageId = "msg1",
                RawMessage = "",
                InitialVariables = [],
            }
        );

        // The failure inside the "then" branch is never caught outside the tree walker — it aborts the
        // run instead of being handled by the "else" branch, diverging from the tree-capable outcome
        // above for the identical persisted pipeline.
        flatResult.Outcome.Should().NotBe(PipelineOutcome.Completed);
    }

    // ─── break / continue (S-PIPE-TREE-d1, pipeline-control-flow.md D3) ────────

    [Fact]
    public async Task Break_StopsFurtherIterations_StepsAfterLoopStillRun()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep loopStep = NewStep(
            pipelineId,
            null,
            null,
            "loop",
            """{"mode":"repeat","count":5}""",
            0
        );
        PipelineStep recordLeaf = NewLeaf(
            pipelineId,
            loopStep.Id,
            null,
            0,
            "record_loop",
            "{\"type\":\"record_loop\"}"
        );
        PipelineStep breakLeaf = NewLeaf(
            pipelineId,
            loopStep.Id,
            null,
            1,
            "break_at_index",
            """{"type":"break_at_index","target":"2"}"""
        );
        PipelineStep afterLoop = NewLeaf(
            pipelineId,
            null,
            null,
            1,
            "set_variable",
            """{"type":"set_variable","name":"marker","value":"after"}"""
        );

        db.PipelineSteps.AddRange(loopStep, recordLeaf, breakLeaf, afterLoop);
        await db.SaveChangesAsync();

        RecordingLoopAction recorder = new();
        PipelineEngine engine = CreateEngine(db, [recorder, new ConditionalBreakAction()]);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        result.Outcome.Should().Be(PipelineOutcome.Completed);
        // The loop body still runs index 2 (break fires AFTER the record leaf) then stops — index 3
        // and 4 never run.
        recorder.Invocations.Select(i => i.Index).Should().Equal("0", "1", "2");
        result
            .StepLogs[^1]
            .Output.Should()
            .Be("marker=after", "a step after the loop must still run");
    }

    [Fact]
    public async Task Continue_SkipsRemainingStepsOfThatIterationOnly_NextIterationRuns()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep loopStep = NewStep(
            pipelineId,
            null,
            null,
            "loop",
            """{"mode":"repeat","count":3}""",
            0
        );
        // continue check runs FIRST in the body — proves it skips the record leaf that follows it,
        // for that iteration only.
        PipelineStep continueLeaf = NewLeaf(
            pipelineId,
            loopStep.Id,
            null,
            0,
            "continue_at_index",
            """{"type":"continue_at_index","target":"1"}"""
        );
        PipelineStep recordLeaf = NewLeaf(
            pipelineId,
            loopStep.Id,
            null,
            1,
            "record_loop",
            "{\"type\":\"record_loop\"}"
        );

        db.PipelineSteps.AddRange(loopStep, continueLeaf, recordLeaf);
        await db.SaveChangesAsync();

        RecordingLoopAction recorder = new();
        PipelineEngine engine = CreateEngine(db, [recorder, new ConditionalContinueAction()]);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        result.Outcome.Should().Be(PipelineOutcome.Completed);
        // Index 1's record leaf was skipped by continue, but iterations 0 and 2 both ran normally.
        recorder.Invocations.Select(i => i.Index).Should().Equal("0", "2");
    }

    [Fact]
    public async Task NestedLoop_InnerBreak_LeavesOuterLoopStillIterating()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep outerLoop = NewStep(
            pipelineId,
            null,
            null,
            "loop",
            """{"mode":"repeat","count":3}""",
            0
        );
        PipelineStep innerLoop = NewStep(
            pipelineId,
            outerLoop.Id,
            null,
            "loop",
            """{"mode":"repeat","count":3}""",
            0
        );
        PipelineStep innerRecordLeaf = NewLeaf(
            pipelineId,
            innerLoop.Id,
            null,
            0,
            "record_inner",
            "{\"type\":\"record_inner\"}"
        );
        PipelineStep innerBreakLeaf = NewLeaf(
            pipelineId,
            innerLoop.Id,
            null,
            1,
            "break_at_index",
            """{"type":"break_at_index","target":"1"}"""
        );
        // Runs AFTER the inner loop finishes, once per outer iteration — proves the outer loop kept
        // going despite the inner loop breaking early every single time.
        PipelineStep outerRecordLeaf = NewLeaf(
            pipelineId,
            outerLoop.Id,
            null,
            1,
            "record_outer",
            "{\"type\":\"record_outer\"}"
        );

        db.PipelineSteps.AddRange(
            outerLoop,
            innerLoop,
            innerRecordLeaf,
            innerBreakLeaf,
            outerRecordLeaf
        );
        await db.SaveChangesAsync();

        CountingAction innerRecorder = new() { ActionType = "record_inner" };
        CountingAction outerRecorder = new() { ActionType = "record_outer" };
        PipelineEngine engine = CreateEngine(
            db,
            [innerRecorder, outerRecorder, new ConditionalBreakAction()]
        );
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        result.Outcome.Should().Be(PipelineOutcome.Completed);
        outerRecorder.Count.Should().Be(3, "the outer loop must complete all 3 iterations");
        innerRecorder
            .Count.Should()
            .Be(
                6,
                "each of the 3 outer passes re-runs the inner loop, which records index 0 and 1 (2x) before breaking at index 1"
            );
    }

    [Fact]
    public async Task Break_InsideTryInsideLoop_ExitsLoop_IsNotTreatedAsCaughtError()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep loopStep = NewStep(
            pipelineId,
            null,
            null,
            "loop",
            """{"mode":"repeat","count":5}""",
            0
        );
        PipelineStep tryStep = NewStep(pipelineId, loopStep.Id, null, "try", "{}", 0);
        PipelineStep recordLeaf = NewLeaf(
            pipelineId,
            tryStep.Id,
            "then",
            0,
            "record_loop",
            "{\"type\":\"record_loop\"}"
        );
        PipelineStep breakLeaf = NewLeaf(
            pipelineId,
            tryStep.Id,
            "then",
            1,
            "break_at_index",
            """{"type":"break_at_index","target":"1"}"""
        );
        // The catch arm must NEVER run — a break is not a caught failure.
        PipelineStep catchLeaf = NewLeaf(
            pipelineId,
            tryStep.Id,
            "else",
            0,
            "set_variable",
            """{"type":"set_variable","name":"marker","value":"caught"}"""
        );

        db.PipelineSteps.AddRange(loopStep, tryStep, recordLeaf, breakLeaf, catchLeaf);
        await db.SaveChangesAsync();

        RecordingLoopAction recorder = new();
        PipelineEngine engine = CreateEngine(db, [recorder, new ConditionalBreakAction()]);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        result
            .Outcome.Should()
            .Be(PipelineOutcome.Completed, "a break is deliberate control flow, never a failure");
        recorder.Invocations.Select(i => i.Index).Should().Equal("0", "1");
        result
            .StepLogs.Should()
            .NotContain(
                l => l.Output == "marker=caught",
                "the catch arm must never run for a break"
            );
    }

    [Fact]
    public async Task Break_OutsideAnyLoop_IsAnHonestNoOp_SubsequentStepsStillRunAndOutcomeIsCompleted()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep breakLeaf = NewLeaf(
            pipelineId,
            null,
            null,
            0,
            "break",
            """{"type":"break"}"""
        );
        PipelineStep afterLeaf = NewLeaf(
            pipelineId,
            null,
            null,
            1,
            "set_variable",
            """{"type":"set_variable","name":"marker","value":"after"}"""
        );

        db.PipelineSteps.AddRange(breakLeaf, afterLeaf);
        await db.SaveChangesAsync();

        PipelineEngine engine = CreateEngine(db, []);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        result
            .Outcome.Should()
            .Be(
                PipelineOutcome.Completed,
                "no enclosing loop to break — an honest no-op, never a silent abort"
            );
        result.StepLogs.Should().HaveCount(2);
        result.StepLogs[0].Succeeded.Should().BeTrue();
        result
            .StepLogs[1]
            .Output.Should()
            .Be("marker=after", "the step after the no-op break still runs");
    }

    [Fact]
    public async Task Continue_OutsideAnyLoop_IsAnHonestNoOp_SubsequentStepsStillRunAndOutcomeIsCompleted()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep continueLeaf = NewLeaf(
            pipelineId,
            null,
            null,
            0,
            "continue",
            """{"type":"continue"}"""
        );
        PipelineStep afterLeaf = NewLeaf(
            pipelineId,
            null,
            null,
            1,
            "set_variable",
            """{"type":"set_variable","name":"marker","value":"after"}"""
        );

        db.PipelineSteps.AddRange(continueLeaf, afterLeaf);
        await db.SaveChangesAsync();

        PipelineEngine engine = CreateEngine(db, []);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        result
            .Outcome.Should()
            .Be(
                PipelineOutcome.Completed,
                "no enclosing loop to continue — an honest no-op, never a silent abort"
            );
        result.StepLogs.Should().HaveCount(2);
        result.StepLogs[0].Succeeded.Should().BeTrue();
        result
            .StepLogs[1]
            .Output.Should()
            .Be("marker=after", "the step after the no-op continue still runs");
    }

    // ─── recursion depth ──────────────────────────────────────────────────────

    [Fact]
    public async Task NestedIfChain_BeyondMaxRecursionDepth_AbortsCleanly_LeafNeverRuns()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        List<PipelineStep> steps = [];
        List<PipelineStepCondition> conditions = [];

        Guid? parentId = null;
        string? branch = null;
        PipelineStep last = null!;
        // 9 nested if-blocks: the engine caps block-nesting depth at 8, so the 9th's arm must never run.
        for (int level = 0; level < 9; level++)
        {
            PipelineStep ifStep = NewStep(pipelineId, parentId, branch, "if", "{}", 0);
            PipelineStepCondition leaf = NewLeafCondition(ifStep.Id, null, 0, desiredResult: true);
            steps.Add(ifStep);
            conditions.Add(leaf);
            parentId = ifStep.Id;
            branch = "then";
            last = ifStep;
        }

        PipelineStep innermostLeaf = NewLeaf(
            pipelineId,
            last.Id,
            "then",
            0,
            "set_variable",
            """{"type":"set_variable","name":"marker","value":"unreachable"}"""
        );
        steps.Add(innermostLeaf);

        db.PipelineSteps.AddRange(steps);
        db.PipelineStepConditions.AddRange(conditions);
        await db.SaveChangesAsync();

        PipelineEngine engine = CreateEngine(db, []);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        result.Outcome.Should().Be(PipelineOutcome.AbortedBudget);
        result.ErrorMessage.Should().Be("max_recursion_depth_exceeded");
        result
            .StepsExecuted.Should()
            .Be(0, "the innermost leaf must never run — a clean abort, not a crash");
        db.PipelineExecutions.Single().Status.Should().Be("limit_reached");
    }

    // ─── flat DB pipelines: zero behaviour change ──────────────────────────────

    [Fact]
    public async Task FlatDbPipeline_NoBlockKindNoParent_ExecutesLikeBeforeViaOriginalFlatPath()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep first = NewLeaf(
            pipelineId,
            null,
            null,
            0,
            "set_variable",
            """{"type":"set_variable","name":"x","value":"1"}"""
        );
        PipelineStep second = NewLeaf(pipelineId, null, null, 1, "stop", """{"type":"stop"}""");

        db.PipelineSteps.AddRange(first, second);
        await db.SaveChangesAsync();

        PipelineEngine engine = CreateEngine(db, []);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        // Same outcome shape as the JSON-path equivalent (ExecuteAsync_SetVariable_StoresInContext):
        // a trailing deliberate `stop` reports Stopped, both steps logged.
        result.Outcome.Should().Be(PipelineOutcome.Stopped);
        result.StepLogs.Should().HaveCount(2);
        result.Total.Should().Be(2);
    }

    /// <summary>
    /// Regression, 2026-09-02 raid-commit incident: every real seeder (RaidFlowSeeder,
    /// RaidCommitFlowSeeder, ...) writes <c>PipelineStep.ConfigJson</c> WITHOUT an embedded
    /// <c>"type"</c> — the action type always lives in the separate <c>ActionType</c> column, and
    /// <c>BuildFlatDefinition</c> is documented to backfill it from there. But
    /// <see cref="ActionDefinition.Type"/> is a `required` member, so deserializing raw
    /// <c>ConfigJson</c> straight into <c>ActionDefinition</c> threw on the missing member before the
    /// backfill ever ran — every step in the pipeline silently vanished (caught into a null and
    /// skipped) and the run reported Completed having executed nothing at all. Confirmed live: the
    /// reactive raid-commit pipeline (stop stream / pause music / confirm in chat) ran in 7ms with zero
    /// steps executed. Every test elsewhere in this file embeds <c>"type"</c> in its own ConfigJson
    /// fixtures, which is exactly why this went undetected — this test deliberately matches the REAL
    /// seeder shape instead.
    /// </summary>
    [Fact]
    public async Task FlatDbPipeline_ConfigJsonWithoutEmbeddedType_StillExecutes()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep first = NewLeaf(
            pipelineId,
            null,
            null,
            0,
            "set_variable",
            """{"name":"x","value":"1"}"""
        );
        PipelineStep second = NewLeaf(pipelineId, null, null, 1, "stop", "{}");

        db.PipelineSteps.AddRange(first, second);
        await db.SaveChangesAsync();

        PipelineEngine engine = CreateEngine(db, []);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        result.Outcome.Should().Be(PipelineOutcome.Stopped);
        result
            .StepsExecuted.Should()
            .Be(
                2,
                "both steps must actually run, not silently vanish for lacking an embedded type"
            );
        result.Total.Should().Be(2);
    }

    /// <summary>Same regression as <see cref="FlatDbPipeline_ConfigJsonWithoutEmbeddedType_StillExecutes"/>
    /// but for a leaf nested inside a block (RunTreeAsync's leaf executor, a separate deserialize call
    /// site from the flat path).</summary>
    [Fact]
    public async Task TreeLeaf_ConfigJsonWithoutEmbeddedType_StillExecutes()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep ifStep = NewStep(pipelineId, null, null, "if", "{}", 0);
        PipelineStepCondition alwaysTrue = NewLeafCondition(
            ifStep.Id,
            null,
            0,
            desiredResult: true
        );
        CountingAction counted = new() { ActionType = "counted" };
        PipelineStep leaf = NewLeaf(pipelineId, ifStep.Id, "then", 0, "counted", "{}");

        db.PipelineSteps.AddRange(ifStep, leaf);
        db.PipelineStepConditions.Add(alwaysTrue);
        await db.SaveChangesAsync();

        PipelineEngine engine = CreateEngine(db, [counted]);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        result.Outcome.Should().Be(PipelineOutcome.Completed);
        counted.Count.Should().Be(1, "the leaf must actually run, not silently vanish");
    }

    /// <summary>
    /// Regression, 2026-09-02 raid-commit incident (part 2): after fixing the ConfigJson-lacking-type
    /// bug above, the raid-commit pipeline STILL failed live — <c>obs_streaming</c> failed (OBS not
    /// connected) and aborted the whole run even though its DB row carries
    /// <c>ContinueOnError=true</c>, because <c>BuildFlatDefinition</c> never copied that column onto
    /// the translated <see cref="PipelineStepDefinition"/> — every flat DB-backed step ran as if
    /// ContinueOnError were always false.
    /// </summary>
    [Fact]
    public async Task FlatDbPipeline_ContinueOnErrorIsHonoredNotSilentlyDropped()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep failing = NewLeaf(
            pipelineId,
            null,
            null,
            0,
            "always_fail",
            """{"type":"always_fail"}"""
        );
        failing.ContinueOnError = true;
        CountingAction afterCounter = new() { ActionType = "counted" };
        PipelineStep after = NewLeaf(
            pipelineId,
            null,
            null,
            1,
            "counted",
            """{"type":"counted"}"""
        );

        db.PipelineSteps.AddRange(failing, after);
        await db.SaveChangesAsync();

        PipelineEngine engine = CreateEngine(db, [new AlwaysFailAction(), afterCounter]);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        afterCounter
            .Count.Should()
            .Be(1, "the step after a ContinueOnError=true failure must still run");
        result.Outcome.Should().Be(PipelineOutcome.Completed);
    }

    /// <summary>Regression, 2026-10-18: a stop_on_match step with no condition matched nothing, so the
    /// run goes on (the Raid command lost its ending scene and chat lines to this).</summary>
    [Fact]
    public async Task FlatDbPipeline_StopOnMatchWithoutConditionRunsEveryStep()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        CountingAction firstCounter = new() { ActionType = "first" };
        PipelineStep first = NewLeaf(pipelineId, null, null, 0, "first", """{"type":"first"}""");
        first.StopOnMatch = true;
        CountingAction secondCounter = new() { ActionType = "second" };
        PipelineStep second = NewLeaf(pipelineId, null, null, 1, "second", """{"type":"second"}""");

        db.PipelineSteps.AddRange(first, second);
        await db.SaveChangesAsync();

        PipelineEngine engine = CreateEngine(db, [firstCounter, secondCounter]);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        firstCounter.Count.Should().Be(1);
        secondCounter.Count.Should().Be(1);
        result.Outcome.Should().Be(PipelineOutcome.Completed);
    }

    /// <summary>Same, for a leaf nested inside a block (the tree walker).</summary>
    [Fact]
    public async Task TreeLeaf_StopOnMatchWithoutConditionRunsEveryStep()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep ifStep = NewStep(pipelineId, null, null, "if", "{}", 0);
        PipelineStepCondition alwaysTrue = NewLeafCondition(
            ifStep.Id,
            null,
            0,
            desiredResult: true
        );
        CountingAction firstCounter = new() { ActionType = "first" };
        PipelineStep first = NewLeaf(
            pipelineId,
            ifStep.Id,
            "then",
            0,
            "first",
            """{"type":"first"}"""
        );
        first.StopOnMatch = true;
        CountingAction secondCounter = new() { ActionType = "second" };
        PipelineStep second = NewLeaf(pipelineId, null, null, 1, "second", """{"type":"second"}""");

        db.PipelineSteps.AddRange(ifStep, first, second);
        db.PipelineStepConditions.Add(alwaysTrue);
        await db.SaveChangesAsync();

        PipelineEngine engine = CreateEngine(db, [firstCounter, secondCounter]);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        firstCounter.Count.Should().Be(1);
        secondCounter.Count.Should().Be(1);
        result.Outcome.Should().Be(PipelineOutcome.Completed);
    }

    /// <summary>
    /// Regression, 2026-10-16 cheer incident: one 100-bit cheer spoke two bot TTS lines. The channel's
    /// cheer pipeline reads the message (stop_on_match) and only otherwise speaks the "silent cheer"
    /// line. The rows lost stop_on_match, so the silent line ran after the message as well.
    /// </summary>
    [Fact]
    public async Task FlatDbPipeline_StopOnMatchStopsTheRunAfterAMatchedStep()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        CountingAction matchedCounter = new() { ActionType = "matched" };
        PipelineStep matched = NewLeaf(
            pipelineId,
            null,
            null,
            0,
            "matched",
            """{"type":"matched"}"""
        );
        matched.StopOnMatch = true;
        CountingAction fallbackCounter = new() { ActionType = "fallback" };
        PipelineStep fallback = NewLeaf(
            pipelineId,
            null,
            null,
            1,
            "fallback",
            """{"type":"fallback"}"""
        );

        db.PipelineSteps.AddRange(matched, fallback);
        db.PipelineStepConditions.Add(NewLeafCondition(matched.Id, null, 0, desiredResult: true));
        await db.SaveChangesAsync();

        PipelineEngine engine = CreateEngine(db, [matchedCounter, fallbackCounter]);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        matchedCounter.Count.Should().Be(1);
        fallbackCounter
            .Count.Should()
            .Be(0, "a matched stop_on_match step must end the run before the fallback step");
        result.Outcome.Should().Be(PipelineOutcome.Stopped);
    }

    /// <summary>Same regression as <see cref="FlatDbPipeline_StopOnMatchStopsTheRunAfterAMatchedStep"/>
    /// for a leaf nested inside a block, run by the tree walker.</summary>
    [Fact]
    public async Task TreeLeaf_StopOnMatchStopsTheRun()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep ifStep = NewStep(pipelineId, null, null, "if", "{}", 0);
        PipelineStepCondition alwaysTrue = NewLeafCondition(
            ifStep.Id,
            null,
            0,
            desiredResult: true
        );
        CountingAction matchedCounter = new() { ActionType = "matched" };
        PipelineStep matched = NewLeaf(
            pipelineId,
            ifStep.Id,
            "then",
            0,
            "matched",
            """{"type":"matched"}"""
        );
        matched.StopOnMatch = true;
        CountingAction fallbackCounter = new() { ActionType = "fallback" };
        PipelineStep fallback = NewLeaf(
            pipelineId,
            null,
            null,
            1,
            "fallback",
            """{"type":"fallback"}"""
        );

        db.PipelineSteps.AddRange(ifStep, matched, fallback);
        db.PipelineStepConditions.Add(alwaysTrue);
        db.PipelineStepConditions.Add(NewLeafCondition(matched.Id, null, 0, desiredResult: true));
        await db.SaveChangesAsync();

        PipelineEngine engine = CreateEngine(db, [matchedCounter, fallbackCounter]);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        matchedCounter.Count.Should().Be(1);
        fallbackCounter.Count.Should().Be(0);
        result.Outcome.Should().Be(PipelineOutcome.Stopped);
    }

    /// <summary>Same regression as <see cref="FlatDbPipeline_ContinueOnErrorIsHonoredNotSilentlyDropped"/>
    /// but for a leaf nested inside a block — <c>ExecuteLeafAsync</c> (the tree walker's leaf executor)
    /// never consulted <c>step.ContinueOnError</c> at all, so a block-nested step failing always
    /// aborted the whole run regardless of the flag.</summary>
    [Fact]
    public async Task TreeLeaf_ContinueOnErrorIsHonoredNotIgnoredEntirely()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep ifStep = NewStep(pipelineId, null, null, "if", "{}", 0);
        PipelineStepCondition alwaysTrue = NewLeafCondition(
            ifStep.Id,
            null,
            0,
            desiredResult: true
        );
        PipelineStep failing = NewLeaf(
            pipelineId,
            ifStep.Id,
            "then",
            0,
            "always_fail",
            """{"type":"always_fail"}"""
        );
        failing.ContinueOnError = true;
        CountingAction afterCounter = new() { ActionType = "counted" };
        PipelineStep after = NewLeaf(
            pipelineId,
            ifStep.Id,
            "then",
            1,
            "counted",
            """{"type":"counted"}"""
        );

        db.PipelineSteps.AddRange(ifStep, failing, after);
        db.PipelineStepConditions.Add(alwaysTrue);
        await db.SaveChangesAsync();

        PipelineEngine engine = CreateEngine(db, [new AlwaysFailAction(), afterCounter]);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        afterCounter
            .Count.Should()
            .Be(1, "the sibling after a ContinueOnError=true failure must still run");
        result.Outcome.Should().Be(PipelineOutcome.Completed);
    }

    /// <summary>Adversarial case the original break/continue slice did not cover: a <c>break</c> inside a
    /// <c>switch</c> that is itself inside a <c>loop</c>. In many engines break is captured by the nearest
    /// enclosing construct, so it would exit only the SWITCH and let the loop keep iterating — the existing
    /// tests would still pass while the behaviour is wrong. Here the loop must stop.</summary>
    [Fact]
    public async Task Break_InsideSwitchInsideLoop_ExitsTheLoop_NotJustTheSwitch()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep loopStep = NewStep(
            pipelineId,
            null,
            null,
            "loop",
            """{"mode":"repeat","count":5}""",
            0
        );
        PipelineStep switchStep = NewStep(
            pipelineId,
            loopStep.Id,
            null,
            "switch",
            """{"value":"go"}""",
            0
        );
        PipelineStep caseStep = NewStep(
            pipelineId,
            switchStep.Id,
            null,
            "switch_case",
            """{"match":"go"}""",
            0
        );
        PipelineStep recordLeaf = NewLeaf(
            pipelineId,
            caseStep.Id,
            null,
            0,
            "record_inner",
            "{\"type\":\"record_inner\"}"
        );
        PipelineStep breakLeaf = NewLeaf(
            pipelineId,
            caseStep.Id,
            null,
            1,
            "break_at_index",
            """{"type":"break_at_index","target":"0"}"""
        );
        // Sits AFTER the switch inside the loop body: if break only escaped the switch, this would still
        // run on every iteration and the loop would complete all 5 passes.
        PipelineStep afterSwitchLeaf = NewLeaf(
            pipelineId,
            loopStep.Id,
            null,
            1,
            "record_outer",
            "{\"type\":\"record_outer\"}"
        );

        db.PipelineSteps.AddRange(
            loopStep,
            switchStep,
            caseStep,
            recordLeaf,
            breakLeaf,
            afterSwitchLeaf
        );
        await db.SaveChangesAsync();

        CountingAction innerRecorder = new() { ActionType = "record_inner" };
        CountingAction afterRecorder = new() { ActionType = "record_outer" };
        PipelineEngine engine = CreateEngine(
            db,
            [innerRecorder, afterRecorder, new ConditionalBreakAction()]
        );
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        result.Outcome.Should().Be(PipelineOutcome.Completed);
        innerRecorder
            .Count.Should()
            .Be(1, "the switch case body runs once, on the only iteration before the break");
        afterRecorder
            .Count.Should()
            .Be(
                0,
                "break must exit the LOOP, so the step after the switch never runs; if break only escaped the switch this would be 5"
            );
    }

    // ─── S-PIPE-TREE-d2: run_pipeline (inline/detached) + return_value ────────

    [Fact]
    public async Task RunPipelineInline_PassesArgs_CalleeReturnsValue_CallerUsesItNextStep()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid callerPipelineId = Guid.NewGuid();
        Guid calleePipelineId = Guid.NewGuid();

        db.Pipelines.Add(NewPipelineRow(calleePipelineId, TestChannel));

        // Callee: records the arg it was called with, then returns "42".
        PipelineStep calleeRecordArg = NewLeaf(
            calleePipelineId,
            null,
            null,
            0,
            "record_arg",
            """{"type":"record_arg"}"""
        );
        PipelineStep calleeReturn = NewLeaf(
            calleePipelineId,
            null,
            null,
            1,
            "return_value",
            """{"type":"return_value","value":"42"}"""
        );

        // Caller: run_pipeline inline (with one arg), then a step that reads {{call.result}}.
        PipelineStep callerRunPipeline = NewLeaf(
            callerPipelineId,
            null,
            null,
            0,
            "run_pipeline",
            $$"""{"type":"run_pipeline","pipeline":"{{calleePipelineId}}","mode":"inline","args":["hello"]}"""
        );
        PipelineStep callerRecordResult = NewLeaf(
            callerPipelineId,
            null,
            null,
            1,
            "record_result",
            """{"type":"record_result"}"""
        );

        db.PipelineSteps.AddRange(
            calleeRecordArg,
            calleeReturn,
            callerRunPipeline,
            callerRecordResult
        );
        await db.SaveChangesAsync();

        RecordingValueAction argRecorder = new()
        {
            ActionType = "record_arg",
            VariableKey = "args.1",
        };
        RecordingValueAction resultRecorder = new()
        {
            ActionType = "record_result",
            VariableKey = "call.result",
        };
        PipelineEngine engine = CreateEngine(db, [argRecorder, resultRecorder]);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(callerPipelineId));

        result.Outcome.Should().Be(PipelineOutcome.Completed);
        argRecorder.Seen.Should().Equal("hello");
        resultRecorder.Seen.Should().Equal("42");
    }

    [Fact]
    public async Task RunPipelineInline_CrossChannelTarget_FailsAndNeverRunsTheOtherChannelsSteps()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid otherChannel = Guid.Parse("0192a000-0000-7000-8000-0000000000f2");
        Guid callerPipelineId = Guid.NewGuid();
        Guid foreignPipelineId = Guid.NewGuid();

        // Owned by a DIFFERENT channel than the caller.
        db.Pipelines.Add(NewPipelineRow(foreignPipelineId, otherChannel));

        PipelineStep foreignLeaf = NewLeaf(
            foreignPipelineId,
            null,
            null,
            0,
            "record_foreign",
            """{"type":"record_foreign"}"""
        );
        PipelineStep callerRunPipeline = NewLeaf(
            callerPipelineId,
            null,
            null,
            0,
            "run_pipeline",
            $$"""{"type":"run_pipeline","pipeline":"{{foreignPipelineId}}","mode":"inline"}"""
        );

        db.PipelineSteps.AddRange(foreignLeaf, callerRunPipeline);
        await db.SaveChangesAsync();

        CountingAction foreignRecorder = new() { ActionType = "record_foreign" };
        PipelineEngine engine = CreateEngine(db, [foreignRecorder]);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(callerPipelineId));

        result.Outcome.Should().Be(PipelineOutcome.PartiallyFailed);
        foreignRecorder.Count.Should().Be(0, "none of the other channel's steps may execute");
    }

    [Fact]
    public async Task RunPipelineInline_SelfRecursion_AbortsAtMaxRecursionDepth_InnermostNeverRuns()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        db.Pipelines.Add(NewPipelineRow(pipelineId, TestChannel));

        // A pipeline that calls ITSELF inline every time it runs — the classic unbounded-cycle shape
        // control-flow D4 exists to bound. Every level records before recursing, so the recorder's
        // count is exactly how many levels the engine actually entered.
        PipelineStep countStep = NewLeaf(
            pipelineId,
            null,
            null,
            0,
            "count_calls",
            """{"type":"count_calls"}"""
        );
        PipelineStep recurseStep = NewLeaf(
            pipelineId,
            null,
            null,
            1,
            "run_pipeline",
            $$"""{"type":"run_pipeline","pipeline":"{{pipelineId}}","mode":"inline"}"""
        );

        db.PipelineSteps.AddRange(countStep, recurseStep);
        await db.SaveChangesAsync();

        CountingAction counter = new() { ActionType = "count_calls" };
        PipelineEngine engine = CreateEngine(db, [counter]);

        // Proof the run terminates at all (never hangs, never stack-overflows the test process) is
        // that this call returns within the test's own timeout.
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        result.Outcome.Should().Be(PipelineOutcome.PartiallyFailed);
        counter
            .Count.Should()
            .Be(
                9,
                "the top-level run plus 8 nested inline calls (CallDepth 0..7 all proceed) is exactly "
                    + "MaxRecursionDepth=8 levels of actual work; the 9th attempted call is rejected "
                    + "before its own body — including its own count_calls leaf — ever runs"
            );
    }

    [Fact]
    public async Task RunPipelineInline_FailingCallee_CaughtByTryAtCallSite()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid callerPipelineId = Guid.NewGuid();
        Guid calleePipelineId = Guid.NewGuid();

        db.Pipelines.Add(NewPipelineRow(calleePipelineId, TestChannel));

        PipelineStep calleeFailingLeaf = NewLeaf(
            calleePipelineId,
            null,
            null,
            0,
            "always_fail",
            """{"type":"always_fail"}"""
        );

        PipelineStep tryStep = NewStep(callerPipelineId, null, null, "try", "{}", 0);
        PipelineStep tryRunPipeline = NewLeaf(
            callerPipelineId,
            tryStep.Id,
            "then",
            0,
            "run_pipeline",
            $$"""{"type":"run_pipeline","pipeline":"{{calleePipelineId}}","mode":"inline"}"""
        );
        PipelineStep catchMarker = NewLeaf(
            callerPipelineId,
            tryStep.Id,
            "else",
            0,
            "caught_marker",
            """{"type":"caught_marker"}"""
        );

        db.PipelineSteps.AddRange(calleeFailingLeaf, tryStep, tryRunPipeline, catchMarker);
        await db.SaveChangesAsync();

        CountingAction caughtMarker = new() { ActionType = "caught_marker" };
        PipelineEngine engine = CreateEngine(db, [new AlwaysFailAction(), caughtMarker]);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(callerPipelineId));

        result.Outcome.Should().Be(PipelineOutcome.Completed);
        caughtMarker.Count.Should().Be(1, "the try's catch arm must run once the callee failed");
    }

    // ─── S-PIPE-TREE-d2b(a): named parameters ──────────────────────────────────

    [Fact]
    public async Task RunPipelineInline_NamedArgs_BindByName_RegardlessOfCallerOrder()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid callerPipelineId = Guid.NewGuid();
        Guid calleePipelineId = Guid.NewGuid();

        // Callee declares TWO named parameters, "first" and "second".
        db.Pipelines.Add(
            NewPipelineRow(calleePipelineId, TestChannel, parameterNames: ["first", "second"])
        );

        PipelineStep calleeRecordFirst = NewLeaf(
            calleePipelineId,
            null,
            null,
            0,
            "record_first",
            """{"type":"record_first"}"""
        );
        PipelineStep calleeRecordSecond = NewLeaf(
            calleePipelineId,
            null,
            null,
            1,
            "record_second",
            """{"type":"record_second"}"""
        );

        // Caller lists the JSON object keys in the OPPOSITE order of the callee's declared parameter
        // order — proving binding is by NAME, never by position/enumeration order.
        PipelineStep callerRunPipeline = NewLeaf(
            callerPipelineId,
            null,
            null,
            0,
            "run_pipeline",
            $$$"""
            {"type":"run_pipeline","pipeline":"{{{calleePipelineId}}}","mode":"inline","named_args":{"second":"value-B","first":"value-A"}}
            """
        );

        db.PipelineSteps.AddRange(calleeRecordFirst, calleeRecordSecond, callerRunPipeline);
        await db.SaveChangesAsync();

        RecordingValueAction firstRecorder = new()
        {
            ActionType = "record_first",
            VariableKey = "first",
        };
        RecordingValueAction secondRecorder = new()
        {
            ActionType = "record_second",
            VariableKey = "second",
        };
        PipelineEngine engine = CreateEngine(db, [firstRecorder, secondRecorder]);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(callerPipelineId));

        result.Outcome.Should().Be(PipelineOutcome.Completed);
        firstRecorder.Seen.Should().Equal("value-A");
        secondRecorder.Seen.Should().Equal("value-B");
    }

    [Fact]
    public async Task RunPipelineInline_NamedArgs_TemplatedValue_ResolvesBeforeBinding()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid callerPipelineId = Guid.NewGuid();
        Guid calleePipelineId = Guid.NewGuid();

        db.Pipelines.Add(
            NewPipelineRow(calleePipelineId, TestChannel, parameterNames: ["greeting"])
        );

        PipelineStep calleeRecord = NewLeaf(
            calleePipelineId,
            null,
            null,
            0,
            "record_greeting",
            """{"type":"record_greeting"}"""
        );
        PipelineStep callerRunPipeline = NewLeaf(
            callerPipelineId,
            null,
            null,
            0,
            "run_pipeline",
            $$$"""
            {"type":"run_pipeline","pipeline":"{{{calleePipelineId}}}","mode":"inline","named_args":{"greeting":"{user.name}"}}
            """
        );

        db.PipelineSteps.AddRange(calleeRecord, callerRunPipeline);
        await db.SaveChangesAsync();

        RecordingValueAction greetingRecorder = new()
        {
            ActionType = "record_greeting",
            VariableKey = "greeting",
        };
        PipelineEngine engine = CreateEngine(
            db,
            [greetingRecorder],
            resolverOverride: TestTemplateResolver.Create()
        );
        PipelineExecutionResult result = await engine.ExecuteAsync(
            BuildRequest(
                callerPipelineId,
                initialVariables: new() { ["user.name"] = "Stoney_Eagle" }
            )
        );

        result.Outcome.Should().Be(PipelineOutcome.Completed);
        greetingRecorder
            .Seen.Should()
            .Equal(
                ["Stoney_Eagle"],
                "the user-name template must resolve before the callee ever sees it, not the raw placeholder"
            );
    }

    [Fact]
    public async Task RunPipelineInline_NamedArgs_UnknownName_FailsClosed_CalleeNeverRuns()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid callerPipelineId = Guid.NewGuid();
        Guid calleePipelineId = Guid.NewGuid();

        db.Pipelines.Add(NewPipelineRow(calleePipelineId, TestChannel, parameterNames: ["known"]));

        PipelineStep calleeLeaf = NewLeaf(
            calleePipelineId,
            null,
            null,
            0,
            "record_ran",
            """{"type":"record_ran"}"""
        );
        PipelineStep callerRunPipeline = NewLeaf(
            callerPipelineId,
            null,
            null,
            0,
            "run_pipeline",
            $$$"""
            {"type":"run_pipeline","pipeline":"{{{calleePipelineId}}}","mode":"inline","named_args":{"unknown":"x"}}
            """
        );

        db.PipelineSteps.AddRange(calleeLeaf, callerRunPipeline);
        await db.SaveChangesAsync();

        CountingAction ranMarker = new() { ActionType = "record_ran" };
        PipelineEngine engine = CreateEngine(db, [ranMarker]);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(callerPipelineId));

        result.Outcome.Should().Be(PipelineOutcome.PartiallyFailed);
        ranMarker
            .Count.Should()
            .Be(
                0,
                "an unknown named arg against a callee with declared parameters fails closed before any callee step runs"
            );
    }

    [Fact]
    public async Task RunPipelineDetached_NamedArgs_UnknownName_FailsBeforeCalleeRuns()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid callerPipelineId = Guid.NewGuid();
        Guid calleePipelineId = Guid.NewGuid();
        db.Pipelines.Add(NewPipelineRow(calleePipelineId, TestChannel, parameterNames: ["known"]));
        db.PipelineSteps.AddRange(
            NewLeaf(calleePipelineId, null, null, 0, "record_ran", """{"type":"record_ran"}"""),
            NewLeaf(
                callerPipelineId,
                null,
                null,
                0,
                "run_pipeline",
                $$$"""
                {"type":"run_pipeline","pipeline":"{{{calleePipelineId}}}","mode":"detached","wait":true,"named_args":{"unknown":"x"}}
                """
            )
        );
        await db.SaveChangesAsync();

        CountingAction ranMarker = new() { ActionType = "record_ran" };
        PipelineEngine engine = CreateEngine(db, [ranMarker]);
        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(callerPipelineId));

        result.Outcome.Should().Be(PipelineOutcome.PartiallyFailed);
        ranMarker.Count.Should().Be(0);
        db.PipelineExecutions.Should().ContainSingle();
    }

    [Fact]
    public async Task ReturnValue_TemplatedValue_ResolvesBeforeBecomingCallResult()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid callerPipelineId = Guid.NewGuid();
        Guid calleePipelineId = Guid.NewGuid();

        db.Pipelines.Add(NewPipelineRow(calleePipelineId, TestChannel));

        PipelineStep calleeReturn = NewLeaf(
            calleePipelineId,
            null,
            null,
            0,
            "return_value",
            """{"type":"return_value","value":"{stream.title}"}"""
        );
        PipelineStep callerRunPipeline = NewLeaf(
            callerPipelineId,
            null,
            null,
            0,
            "run_pipeline",
            $$"""{"type":"run_pipeline","pipeline":"{{calleePipelineId}}","mode":"inline"}"""
        );
        PipelineStep callerRecordResult = NewLeaf(
            callerPipelineId,
            null,
            null,
            1,
            "record_result",
            """{"type":"record_result"}"""
        );

        db.PipelineSteps.AddRange(calleeReturn, callerRunPipeline, callerRecordResult);
        await db.SaveChangesAsync();

        RecordingValueAction resultRecorder = new()
        {
            ActionType = "record_result",
            VariableKey = "call.result",
        };
        PipelineEngine engine = CreateEngine(
            db,
            [resultRecorder],
            resolverOverride: TestTemplateResolver.Create()
        );
        PipelineExecutionResult result = await engine.ExecuteAsync(
            BuildRequest(
                callerPipelineId,
                initialVariables: new() { ["stream.title"] = "Live now!" }
            )
        );

        result.Outcome.Should().Be(PipelineOutcome.Completed);
        resultRecorder
            .Seen.Should()
            .Equal(
                ["Live now!"],
                "return_value's templated stream-title must resolve before the caller reads call.result"
            );
    }

    // ─── detached_step: a failing detached action never blocks or aborts the run ──────────────

    /// <summary>
    /// pipeline-tree-and-editor.md §1.1/§2.1/§3.1 item #4 — the exact shape <c>RaidFlowSeeder</c> now
    /// builds for the OBS scene switch (confirmed live 2026-09-01: before this, a step-level
    /// "OBS connection closed" failure on a normal blocking <c>obs_switch_scene</c> step took down the
    /// WHOLE raid pipeline, silently dropping the countdown, "RAID LIVE!", stopping the stream, and
    /// pausing the music). A detached action that fails must be logged and otherwise ignored — every
    /// sibling after it keeps running and the pipeline still reports Completed.
    /// </summary>
    [Fact]
    public async Task A_failing_detached_step_is_logged_but_never_blocks_or_fails_the_rest_of_the_run()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep before = NewLeaf(
            pipelineId,
            null,
            null,
            0,
            "count_before",
            """{"type":"count_before"}"""
        );
        PipelineStep detachedWrapper = NewStep(
            pipelineId,
            null,
            null,
            blockKind: "detached_step",
            blockConfigJson: "{}",
            order: 1
        );
        PipelineStep detachedLeaf = NewLeaf(
            pipelineId,
            detachedWrapper.Id,
            null,
            0,
            "always_fail",
            """{"type":"always_fail"}"""
        );
        PipelineStep after = NewLeaf(
            pipelineId,
            null,
            null,
            2,
            "count_after",
            """{"type":"count_after"}"""
        );

        db.PipelineSteps.AddRange(before, detachedWrapper, detachedLeaf, after);
        await db.SaveChangesAsync();

        CountingAction countBefore = new() { ActionType = "count_before" };
        CountingAction countAfter = new() { ActionType = "count_after" };
        AlwaysFailAction failing = new();
        PipelineEngine engine = CreateEngine(db, [countBefore, countAfter, failing]);

        PipelineExecutionResult result = await engine.ExecuteAsync(BuildRequest(pipelineId));

        result.Outcome.Should().Be(PipelineOutcome.Completed);
        countBefore.Count.Should().Be(1);
        countAfter.Count.Should().Be(1, "the step after the detached block must still run");

        // The detached action runs fire-and-forget (Task.Run, never awaited by the walk), so wait for
        // the action itself to signal rather than for a fixed number of milliseconds to pass. This is
        // the half the old Task.Delay(50) only pretended to check: it slept and then asserted nothing.
        await failing.Ran.WaitAsync(DetachedHangTimeout);
    }

    /// <summary>Same regression as <see cref="FlatDbPipeline_ConfigJsonWithoutEmbeddedType_StillExecutes"/>
    /// but for <c>ExecuteDetachedStep</c> — the OBS-switch-scene-style fire-and-forget leaf, the third
    /// and last call site that used to deserialize <c>ConfigJson</c> straight into
    /// <see cref="ActionDefinition"/>.</summary>
    [Fact]
    public async Task DetachedStep_ConfigJsonWithoutEmbeddedType_StillExecutes()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();

        PipelineStep detachedWrapper = NewStep(
            pipelineId,
            null,
            null,
            blockKind: "detached_step",
            blockConfigJson: "{}",
            order: 0
        );
        CountingAction counted = new() { ActionType = "counted" };
        PipelineStep detachedLeaf = NewLeaf(
            pipelineId,
            detachedWrapper.Id,
            null,
            0,
            "counted",
            "{}"
        );

        db.PipelineSteps.AddRange(detachedWrapper, detachedLeaf);
        await db.SaveChangesAsync();

        PipelineEngine engine = CreateEngine(db, [counted]);
        await engine.ExecuteAsync(BuildRequest(pipelineId));

        // Fire-and-forget (Task.Run, never awaited by the walk): await the action's own signal. The
        // bound is a hang detector, not a timing assertion — if it fires, the leaf genuinely never ran.
        await counted.Ran.WaitAsync(DetachedHangTimeout);
        counted.Count.Should().Be(1, "the detached leaf must actually run, not silently vanish");
    }

    [Fact]
    public async Task Detached_steps_all_run_in_order_and_one_with_a_false_check_does_not()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();
        PipelineStep wrapper = NewStep(
            pipelineId,
            null,
            null,
            blockKind: "detached_step",
            blockConfigJson: "{}",
            order: 0
        );
        PipelineStep first = NewLeaf(pipelineId, wrapper.Id, null, 0, "first", "{}");
        PipelineStep guarded = NewLeaf(pipelineId, wrapper.Id, null, 1, "guarded", "{}");
        guarded.Conditions.Add(NewLeafCondition(guarded.Id, null, 0, desiredResult: false));
        PipelineStep last = NewLeaf(pipelineId, wrapper.Id, null, 2, "last", "{}");
        db.PipelineSteps.AddRange(wrapper, first, guarded, last);
        await db.SaveChangesAsync();

        CountingAction firstAction = new() { ActionType = "first" };
        CountingAction guardedAction = new() { ActionType = "guarded" };
        CountingAction lastAction = new() { ActionType = "last" };
        PipelineEngine engine = CreateEngine(db, [firstAction, guardedAction, lastAction]);

        await engine.ExecuteAsync(BuildRequest(pipelineId));

        await lastAction.Ran.WaitAsync(DetachedHangTimeout);
        firstAction.Count.Should().Be(1);
        guardedAction.Count.Should().Be(0, "its check is false");
        lastAction.Count.Should().Be(1);
    }

    // ─── a switched-off pipeline ──────────────────────────────────────────────

    [Fact]
    public async Task A_switched_off_pipeline_runs_no_step_started_directly_or_from_another_pipeline()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid offId = Guid.NewGuid();
        Guid callerId = Guid.NewGuid();
        NomNomzBot.Domain.Commands.Entities.Pipeline off = NewPipelineRow(offId, TestChannel);
        off.IsEnabled = false;
        db.Pipelines.Add(off);
        db.PipelineSteps.AddRange(
            NewLeaf(offId, null, null, 0, "in_off", "{}"),
            NewLeaf(callerId, null, null, 0, "run_pipeline", $$"""{"pipeline":"{{offId}}"}"""),
            NewLeaf(callerId, null, null, 1, "after_call", "{}")
        );
        await db.SaveChangesAsync();
        CountingAction inOff = new() { ActionType = "in_off" };
        CountingAction afterCall = new() { ActionType = "after_call" };
        PipelineEngine engine = CreateEngine(db, [inOff, afterCall]);

        PipelineExecutionResult direct = await engine.ExecuteAsync(BuildRequest(offId));
        PipelineExecutionResult called = await engine.ExecuteAsync(BuildRequest(callerId));

        inOff.Count.Should().Be(0);
        direct.Outcome.Should().Be(PipelineOutcome.Failed, "a paid reward must be refunded");
        called.Outcome.Should().Be(PipelineOutcome.Completed);
        afterCall.Count.Should().Be(1, "the calling pipeline goes on");
    }

    // ─── the role of the person who started the run ───────────────────────────

    [Fact]
    public async Task A_run_from_outside_chat_carries_the_real_role_of_the_person_who_started_it()
    {
        using PipelineTreeExecutionTestDbContext db = PipelineTreeExecutionTestDbContext.New();
        Guid pipelineId = Guid.NewGuid();
        Guid moderatorId = Guid.NewGuid();
        db.PipelineSteps.Add(NewLeaf(pipelineId, null, null, 0, "record_role", "{}"));
        await db.SaveChangesAsync();
        IRoleResolver roles = Substitute.For<IRoleResolver>();
        roles
            .ResolveEffectiveLevelAsync(moderatorId, TestChannel, Arg.Any<CancellationToken>())
            .Returns(Result.Success(PermissionLevel.Moderator.ToLevelValue()));
        RecordingValueAction recorded = new()
        {
            ActionType = "record_role",
            VariableKey = "user.role",
        };
        PipelineEngine engine = CreateEngine(db, [recorded], roles: roles);

        await engine.ExecuteAsync(
            new()
            {
                BroadcasterId = TestChannel,
                PipelineId = pipelineId,
                TriggeredByUserId = moderatorId.ToString(),
                TriggeredByDisplayName = "Moderator",
            }
        );

        recorded.Seen.Should().Equal("moderator");
    }
}
