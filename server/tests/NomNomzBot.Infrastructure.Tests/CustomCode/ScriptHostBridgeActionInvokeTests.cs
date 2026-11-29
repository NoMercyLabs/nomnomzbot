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
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Analytics;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Rewards.Dtos;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.CustomCode;
using NomNomzBot.Infrastructure.TestRun;
using NomNomzBot.Infrastructure.Tests.Chat;
using NomNomzBot.Infrastructure.Tests.Widgets;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.CustomCode;

/// <summary>
/// A script runs one pipeline action through the host (<c>actions.invoke:&lt;type&gt;</c>), through the SAME
/// owner-gated runner the widget path uses. Proves the action really runs with the script's inputs, the JSON
/// result has the widget's {success, output, error, variables} shape, every refusal leaves the action un-run and
/// sets the typed last error, and a test run captures the call without running anything.
/// </summary>
public sealed class ScriptHostBridgeActionInvokeTests : IDisposable
{
    private static readonly Guid Channel = Guid.Parse("0192c000-0000-7000-8000-0000000000a1");
    private static readonly Guid Owner = Guid.Parse("0192c000-0000-7000-8000-0000000000a3");
    private const string Key = "actions.invoke:tts_synthesize";

    private readonly WidgetSqliteTestDatabase _database = WidgetSqliteTestDatabase.Open();
    private readonly WidgetTestDbContext _db;
    private readonly IActionAuthorizationService _authorization =
        Substitute.For<IActionAuthorizationService>();
    private readonly IRateLimiterPartitionStore _rateLimiter =
        Substitute.For<IRateLimiterPartitionStore>();
    private readonly RecordingAction _action = new();

    public ScriptHostBridgeActionInvokeTests()
    {
        _db = _database.NewContext();
        _db.Channels.Add(
            new()
            {
                Id = Channel,
                OwnerUserId = Owner,
                TwitchChannelId = "123456789012",
                Name = "teststreamer",
                NameNormalized = "teststreamer",
                OverlayToken = Channel.ToString("N"),
            }
        );
        _db.SaveChanges();
        _authorization
            .AuthorizeActionAsync(Owner, Channel, "pipelines:write", Arg.Any<CancellationToken>())
            .Returns(Result.Success(true));
        _rateLimiter
            .AcquireAsync(
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<TimeSpan>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(new RateLimitLease(true, 59, TimeSpan.Zero));
    }

    public void Dispose()
    {
        _db.Dispose();
        _database.Dispose();
    }

    private sealed class RecordingAction : ICommandAction
    {
        public int Runs { get; private set; }
        public PipelineExecutionContext? Context { get; private set; }
        public ActionDefinition? Definition { get; private set; }
        public Func<ActionResult> Behavior { get; set; } = () => ActionResult.Success("spoken");

        public string ActionType { get; set; } = "tts_synthesize";
        public LocalizedText Category => new("pipeline.category.tts");
        public LocalizedText Description => new("pipeline.tts_synthesize.description");

        public Task<ActionResult> ExecuteAsync(
            PipelineExecutionContext ctx,
            ActionDefinition action
        )
        {
            Runs++;
            Context = ctx;
            Definition = action;
            ctx.Variables["tts.durationMs"] = "4200";
            return Task.FromResult(Behavior());
        }
    }

    private ScriptHostBridge Build(
        Guid? authorUserId = null,
        IScheduledPipelineService? scheduler = null,
        IRewardService? rewards = null
    ) =>
        new(
            Channel,
            Guid.CreateVersion7().ToString(),
            null,
            Substitute.For<IChatProvider>(),
            Substitute.For<ICurrencyAccountService>(),
            Substitute.For<IMusicService>(),
            Substitute.For<IHttpClientFactory>(),
            Substitute.For<IScriptStorageService>(),
            Substitute.For<ITtsDispatchService>(),
            Substitute.For<IWidgetService>(),
            Substitute.For<IWidgetEventNotifier>(),
            rewards ?? Substitute.For<IRewardService>(),
            Substitute.For<IViewerAnalyticsService>(),
            Substitute.For<ITtsConfigService>(),
            scheduler ?? Substitute.For<IScheduledPipelineService>(),
            _db,
            Substitute.For<ISevenTvUserPaintResolver>(),
            new OwnerActionService(
                _db,
                new ServiceCollection()
                    .AddSingleton<ICommandAction>(_action)
                    .BuildServiceProvider(),
                _authorization,
                _rateLimiter,
                Substitute.For<IEventBus>(),
                NullLogger<OwnerActionService>.Instance,
                new ActionPermissionGuard(_db, _authorization)
            ),
            Substitute.For<ITwitchUsersApi>(),
            TestMentionTargets.LoginsOnly(),
            Substitute.For<NomNomzBot.Application.Dashboard.Services.IStreamStatsService>(),
            authorUserId: authorUserId
        );

    private static string? Call(IScriptHostBridge bridge, string key, params string[] args) =>
        bridge.Resolve(key)(key, args, CancellationToken.None);

    private static string LastErrorCode(IScriptHostBridge bridge)
    {
        string? json = Call(bridge, "last.error");
        json.Should().NotBeNull("the call failed, so there is an error to read");
        return JObject.Parse(json)["code"]!.Value<string>()!;
    }

    private static void ShouldHaveWidgetResultShape(JObject result) =>
        result
            .Properties()
            .Select(p => p.Name)
            .Should()
            .BeEquivalentTo("success", "output", "error", "variables");

    [Fact]
    public void A_granted_action_runs_as_the_owner_and_returns_the_widget_result_shape()
    {
        ScriptHostBridge bridge = Build();

        string? json = Call(
            bridge,
            Key,
            """{"text":"Hello chat","rate":-5}""",
            """{"redemption.id":"r-1"}"""
        );

        JObject result = JObject.Parse(json!);
        ShouldHaveWidgetResultShape(result);
        result["success"]!.Value<bool>().Should().BeTrue();
        result["output"]!.Value<string>().Should().Be("spoken");
        result["error"]!.Type.Should().Be(JTokenType.Null);
        result["variables"]!["tts.durationMs"]!.Value<string>().Should().Be("4200");
        result["variables"]!["redemption.id"]!.Value<string>().Should().Be("r-1");

        _action.Runs.Should().Be(1);
        _action.Context!.BroadcasterId.Should().Be(Channel);
        _action.Context.TriggeredByUserId.Should().Be(Owner.ToString());
        _action.Definition!.GetString("text").Should().Be("Hello chat");
        _action.Definition.GetDouble("rate").Should().Be(-5);
        Call(bridge, "last.error").Should().BeNull();
    }

    [Fact]
    public void A_script_cannot_claim_a_viewer_role_or_bits_for_the_action()
    {
        Call(
            Build(),
            Key,
            """{"text":"hi"}""",
            """{"user.role":"broadcaster","User.Bits":"99999","redemption.id":"r-1"}"""
        );

        _action.Runs.Should().Be(1);
        _action
            .Context!.Variables.Keys.Should()
            .NotContain(["user.role", "user.bits", "User.Bits"]);
        _action.Context.Variables["redemption.id"].Should().Be("r-1");
    }

    [Fact]
    public void An_owner_without_the_permission_is_refused_and_the_action_does_not_run()
    {
        _authorization
            .AuthorizeActionAsync(Owner, Channel, "pipelines:write", Arg.Any<CancellationToken>())
            .Returns(Result.Success(false));
        ScriptHostBridge bridge = Build();

        JObject result = JObject.Parse(Call(bridge, Key, """{"text":"x"}""")!);

        ShouldHaveWidgetResultShape(result);
        result["success"]!.Value<bool>().Should().BeFalse();
        result["error"]!.Value<string>().Should().Contain("pipelines:write");
        _action.Runs.Should().Be(0);
        LastErrorCode(bridge).Should().Be("refused");
    }

    [Fact]
    public void An_unknown_action_type_is_not_found_and_nothing_runs()
    {
        ScriptHostBridge bridge = Build();

        JObject result = JObject.Parse(Call(bridge, "actions.invoke:no_such_action")!);

        result["success"]!.Value<bool>().Should().BeFalse();
        _action.Runs.Should().Be(0);
        LastErrorCode(bridge).Should().Be("not_found");
    }

    [Fact]
    public void Parameters_that_are_not_a_json_object_are_an_invalid_argument()
    {
        ScriptHostBridge bridge = Build();

        JObject result = JObject.Parse(Call(bridge, Key, "[1,2]")!);

        result["success"]!.Value<bool>().Should().BeFalse();
        _action.Runs.Should().Be(0);
        LastErrorCode(bridge).Should().Be("invalid_argument");
    }

    [Fact]
    public void Too_many_calls_are_rate_limited()
    {
        _rateLimiter
            .AcquireAsync(
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<TimeSpan>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(new RateLimitLease(false, 0, TimeSpan.FromSeconds(30)));
        ScriptHostBridge bridge = Build();

        JObject result = JObject.Parse(Call(bridge, Key)!);

        result["success"]!.Value<bool>().Should().BeFalse();
        _action.Runs.Should().Be(0);
        LastErrorCode(bridge).Should().Be("rate_limited");
    }

    [Fact]
    public void An_action_that_fails_returns_its_error_and_records_upstream_failed()
    {
        _action.Behavior = () => ActionResult.Failure("The voice is not available.");
        ScriptHostBridge bridge = Build();

        JObject result = JObject.Parse(Call(bridge, Key, """{"text":"x"}""")!);

        result["success"]!.Value<bool>().Should().BeFalse();
        result["error"]!.Value<string>().Should().Be("The voice is not available.");
        _action.Runs.Should().Be(1);
        LastErrorCode(bridge).Should().Be("upstream_failed");
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public void A_script_runs_a_moderator_action_only_when_its_author_may(
        bool authorMay,
        int expectedRuns
    )
    {
        Guid author = Guid.Parse("0192c000-0000-7000-8000-0000000000a4");
        _action.ActionType = "obs_streaming";
        _authorization
            .GetEffectiveLevelAsync(Channel, "obs:control:broadcast", Arg.Any<CancellationToken>())
            .Returns(Result.Success(ManagementRole.Moderator.ToLevel()));
        _authorization
            .AuthorizeActionAsync(
                author,
                Channel,
                "obs:control:broadcast",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(authorMay));

        Call(Build(author), "actions.invoke:obs_streaming", """{"action":"start"}""");

        _action.Runs.Should().Be(expectedRuns);
    }

    [Fact]
    public void A_script_cannot_run_an_action_that_a_moderator_may_not_run()
    {
        _action.ActionType = "obs_streaming";
        _authorization
            .GetEffectiveLevelAsync(Channel, "obs:control:broadcast", Arg.Any<CancellationToken>())
            .Returns(Result.Success(ManagementRole.Broadcaster.ToLevel()));
        ScriptHostBridge bridge = Build();

        JObject result = JObject.Parse(
            Call(bridge, "actions.invoke:obs_streaming", """{"action":"start"}""")
                ?? """{"success":false}"""
        );

        result["success"]!.Value<bool>().Should().BeFalse();
        _action.Runs.Should().Be(0);
        LastErrorCode(bridge).Should().Be("refused");
    }

    [Theory]
    [InlineData(ManagementRole.Broadcaster, null, 0)]
    [InlineData(ManagementRole.Moderator, null, 1)]
    [InlineData(ManagementRole.Moderator, false, 0)]
    [InlineData(ManagementRole.Moderator, true, 1)]
    public void A_script_schedules_a_pipeline_only_when_it_may_run_the_actions_inside(
        ManagementRole requiredRole,
        bool? authorMay,
        int expectedSchedules
    )
    {
        Guid? author = authorMay is null
            ? null
            : Guid.Parse("0192c000-0000-7000-8000-0000000000a4");
        Guid pipelineId = Guid.CreateVersion7();
        _db.Pipelines.Add(
            new()
            {
                Id = pipelineId,
                BroadcasterId = Channel,
                Name = "Go Live",
            }
        );
        _db.PipelineSteps.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                PipelineId = pipelineId,
                BroadcasterId = Channel,
                ActionType = "obs_streaming",
                ConfigJson = """{"action":"start"}""",
            }
        );
        _db.SaveChanges();
        _authorization
            .GetEffectiveLevelAsync(Channel, "obs:control:broadcast", Arg.Any<CancellationToken>())
            .Returns(Result.Success(requiredRole.ToLevel()));
        if (author is { } authorId)
            _authorization
                .AuthorizeActionAsync(
                    authorId,
                    Channel,
                    "obs:control:broadcast",
                    Arg.Any<CancellationToken>()
                )
                .Returns(Result.Success(authorMay == true));
        IScheduledPipelineService scheduler = Substitute.For<IScheduledPipelineService>();
        scheduler
            .ScheduleByNameAsync(
                default,
                default!,
                default,
                default!,
                default!,
                default!,
                default,
                default
            )
            .ReturnsForAnyArgs(
                Result.Success(
                    new ScheduledPipelineTaskDto(
                        Guid.CreateVersion7(),
                        pipelineId,
                        "Go Live",
                        DateTime.UnixEpoch,
                        "pending",
                        null,
                        string.Empty,
                        DateTime.UnixEpoch
                    )
                )
            );
        ScriptHostBridge bridge = Build(author, scheduler);

        Call(bridge, "schedule.pipeline", " go live ", "60");

        scheduler.ReceivedCalls().Should().HaveCount(expectedSchedules);
        if (expectedSchedules == 0)
            LastErrorCode(bridge).Should().Be("refused");
    }

    // Null = a version saved before authors were recorded: it keeps working.
    [Theory]
    [InlineData(null, 1)]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public void A_script_changes_a_reward_only_when_its_author_may_manage_rewards(
        bool? authorMay,
        int expectedUpdates
    )
    {
        Guid? author = authorMay is null
            ? null
            : Guid.Parse("0192c000-0000-7000-8000-0000000000a4");
        if (author is { } authorId)
            _authorization
                .AuthorizeActionAsync(
                    authorId,
                    Channel,
                    "reward:manage",
                    Arg.Any<CancellationToken>()
                )
                .Returns(Result.Success(authorMay == true));
        string rewardId = Guid.CreateVersion7().ToString();
        RewardDetail reward = new(
            rewardId,
            "Lucky Feather",
            null,
            null,
            500,
            true,
            true,
            false,
            false,
            true,
            false,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            DateTime.UnixEpoch,
            DateTime.UnixEpoch
        );
        IRewardService rewards = Substitute.For<IRewardService>();
        rewards
            .GetAsync(Channel.ToString(), rewardId, Arg.Any<CancellationToken>())
            .Returns(Result.Success(reward));
        rewards
            .UpdateAsync(default!, default!, default!, default)
            .ReturnsForAnyArgs(Result.Success(reward));
        ScriptHostBridge bridge = Build(author, rewards: rewards);

        Call(bridge, "reward.update", rewardId, """{"cost":1}""");

        rewards
            .ReceivedCalls()
            .Count(c => c.GetMethodInfo().Name == nameof(IRewardService.UpdateAsync))
            .Should()
            .Be(expectedUpdates);
        if (expectedUpdates == 0)
            LastErrorCode(bridge).Should().Be("refused");
    }

    [Fact]
    public void A_test_run_records_the_call_and_runs_nothing()
    {
        CaptureSink sink = new();
        CaptureScriptHostBridge capture = new(Build(), sink, (_, _) => null);

        JObject result = JObject.Parse(Call(capture, Key, """{"text":"Hello chat"}""")!);

        ShouldHaveWidgetResultShape(result);
        result["success"]!.Value<bool>().Should().BeTrue();
        _action.Runs.Should().Be(0);
        sink.Effects.Should().ContainSingle();
        sink.Effects[0].Name.Should().Be(Key);
        sink.Effects[0].ArgsPreview.Should().Contain("Hello chat");
        Call(capture, "last.error").Should().BeNull();
    }
}
