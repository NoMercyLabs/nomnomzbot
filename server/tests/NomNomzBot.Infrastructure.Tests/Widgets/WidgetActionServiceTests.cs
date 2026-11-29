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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Domain.Widgets.Events;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Platform.Deployment;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Widgets;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>
/// widget-sdk.md §8: a widget runs pipeline actions as its channel owner, gated only by the owner's IAM. Proves the
/// action really runs with the widget's parameters and variables, its outputs come back, and every refusal (wrong
/// channel, turned off, unknown action, no permission, too many calls) leaves the action un-run.
/// </summary>
public sealed class WidgetActionServiceTests : IDisposable
{
    private static readonly Guid Broadcaster = Guid.Parse("0192b000-0000-7000-8000-0000000000a1");
    private static readonly Guid OtherBroadcaster = Guid.Parse(
        "0192b000-0000-7000-8000-0000000000a2"
    );
    private static readonly Guid Owner = Guid.Parse("0192b000-0000-7000-8000-0000000000a3");

    private readonly WidgetSqliteTestDatabase _database = WidgetSqliteTestDatabase.Open();
    private readonly IActionAuthorizationService _authorization =
        Substitute.For<IActionAuthorizationService>();
    private readonly IRateLimiterPartitionStore _rateLimiter =
        Substitute.For<IRateLimiterPartitionStore>();
    private readonly RecordingAction _action = new();
    private readonly RecordingEventBus _bus = new();

    public WidgetActionServiceTests()
    {
        _authorization
            .AuthorizeActionAsync(
                Owner,
                Broadcaster,
                "pipelines:write",
                Arg.Any<CancellationToken>()
            )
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

    public void Dispose() => _database.Dispose();

    /// <summary>Stands in for a real action: records what it was handed and writes an output variable.</summary>
    private sealed class RecordingAction : ICommandAction
    {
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
            Context = ctx;
            Definition = action;
            ctx.Variables["tts.durationMs"] = "4200";
            return Task.FromResult(Behavior());
        }
    }

    private async Task<Guid> SeedAsync(Guid broadcasterId, bool enabled = true)
    {
        await using WidgetTestDbContext db = _database.NewContext();
        if (!db.Channels.Any(c => c.Id == broadcasterId))
            db.Channels.Add(
                new()
                {
                    Id = broadcasterId,
                    OwnerUserId = broadcasterId == Broadcaster ? Owner : Guid.CreateVersion7(),
                    TwitchChannelId = broadcasterId.ToString("N")[..12],
                    Name = "teststreamer",
                    NameNormalized = "teststreamer",
                    OverlayToken = broadcasterId.ToString("N"),
                }
            );
        Widget widget = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = broadcasterId,
            Name = "BSOD",
            IsEnabled = enabled,
        };
        db.Widgets.Add(widget);
        await db.SaveChangesAsync();
        return widget.Id;
    }

    private WidgetActionService Service(WidgetTestDbContext db) =>
        new(
            db,
            new OwnerActionService(
                db,
                new ServiceCollection()
                    .AddSingleton<ICommandAction>(_action)
                    .BuildServiceProvider(),
                _authorization,
                _rateLimiter,
                _bus,
                NullLogger<OwnerActionService>.Instance,
                new ActionPermissionGuard(db, _authorization)
            ),
            _rateLimiter
        );

    private static WidgetActionRequest Request(
        Guid widgetId,
        string actionType = "tts_synthesize"
    ) =>
        new(
            Broadcaster,
            widgetId,
            actionType,
            new Dictionary<string, JsonElement>
            {
                ["text"] = JsonSerializer.SerializeToElement("Your PC ran into a problem."),
                ["rate"] = JsonSerializer.SerializeToElement(-5),
            },
            new Dictionary<string, string> { ["redemption.id"] = "redemption-1" }
        );

    [Fact]
    public async Task Runs_the_action_as_the_owner_with_the_widget_inputs_and_returns_its_outputs()
    {
        Guid widgetId = await SeedAsync(Broadcaster);
        await using WidgetTestDbContext db = _database.NewContext();

        Result<WidgetActionOutcome> result = await Service(db).InvokeAsync(Request(widgetId));

        result.IsSuccess.Should().BeTrue();
        result.Value.Succeeded.Should().BeTrue();
        result.Value.Output.Should().Be("spoken");
        result.Value.Variables["tts.durationMs"].Should().Be("4200");
        result.Value.Variables["redemption.id"].Should().Be("redemption-1");

        _action.Context!.BroadcasterId.Should().Be(Broadcaster);
        _action.Context.TriggeredByUserId.Should().Be(Owner.ToString());
        _action.Context.TriggeredByDisplayName.Should().Be("BSOD");
        _action.Definition!.Type.Should().Be("tts_synthesize");
        _action.Definition.GetString("text").Should().Be("Your PC ran into a problem.");
        _action.Definition.GetDouble("rate").Should().Be(-5);
        await _rateLimiter
            .Received(1)
            .AcquireAsync(
                $"widget-action:{widgetId}",
                60,
                TimeSpan.FromMinutes(1),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_widget_cannot_claim_a_viewer_role_or_bits_for_the_action()
    {
        Guid widgetId = await SeedAsync(Broadcaster);
        await using WidgetTestDbContext db = _database.NewContext();
        WidgetActionRequest request = Request(widgetId) with
        {
            Variables = new Dictionary<string, string>
            {
                ["user.role"] = "broadcaster",
                ["user.bits"] = "99999",
                ["redemption.id"] = "redemption-1",
            },
        };

        await Service(db).InvokeAsync(request);

        _action.Context!.Variables.Keys.Should().NotContain(["user.role", "user.bits"]);
        _action.Context.Variables["redemption.id"].Should().Be("redemption-1");
    }

    [Fact]
    public async Task An_action_type_is_matched_regardless_of_case()
    {
        Guid widgetId = await SeedAsync(Broadcaster);
        await using WidgetTestDbContext db = _database.NewContext();

        Result<WidgetActionOutcome> result = await Service(db)
            .InvokeAsync(Request(widgetId, "TTS_Synthesize"));

        result.Value.Succeeded.Should().BeTrue();
        _action.Definition!.Type.Should().Be("tts_synthesize");
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task A_widget_runs_a_moderator_action_only_when_its_version_author_may(
        bool authorMay,
        bool expectedToRun
    )
    {
        Guid author = Guid.Parse("0192b000-0000-7000-8000-0000000000a4");
        Guid widgetId = await SeedAsync(Broadcaster);
        await using (WidgetTestDbContext seed = _database.NewContext())
        {
            WidgetVersion version = new()
            {
                WidgetId = widgetId,
                BroadcasterId = Broadcaster,
                VersionNumber = 1,
                AuthorUserId = author,
                BuildStatus = "success",
                CreatedAt = new DateTime(2026, 11, 29, 0, 0, 0, DateTimeKind.Utc),
            };
            seed.WidgetVersions.Add(version);
            seed.Widgets.Single(w => w.Id == widgetId).ActiveVersionId = version.Id;
            await seed.SaveChangesAsync();
        }
        _action.ActionType = "obs_streaming";
        _authorization
            .GetEffectiveLevelAsync(
                Broadcaster,
                "obs:control:broadcast",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(ManagementRole.Moderator.ToLevel()));
        _authorization
            .AuthorizeActionAsync(
                author,
                Broadcaster,
                "obs:control:broadcast",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(authorMay));
        await using WidgetTestDbContext db = _database.NewContext();

        Result<WidgetActionOutcome> result = await Service(db)
            .InvokeAsync(Request(widgetId, "obs_streaming"));

        result.IsSuccess.Should().Be(expectedToRun);
        (_action.Context is not null).Should().Be(expectedToRun);
    }

    [Fact]
    public async Task An_owner_without_the_permission_is_refused_and_nothing_runs()
    {
        Guid widgetId = await SeedAsync(Broadcaster);
        _authorization
            .AuthorizeActionAsync(
                Owner,
                Broadcaster,
                "pipelines:write",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(false));
        await using WidgetTestDbContext db = _database.NewContext();

        Result<WidgetActionOutcome> result = await Service(db).InvokeAsync(Request(widgetId));

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("FORBIDDEN");
        _action.Context.Should().BeNull();
    }

    [Fact]
    public async Task A_widget_of_another_channel_is_not_found_and_nothing_runs()
    {
        Guid foreignWidgetId = await SeedAsync(OtherBroadcaster);
        await using WidgetTestDbContext db = _database.NewContext();

        Result<WidgetActionOutcome> result = await Service(db)
            .InvokeAsync(Request(foreignWidgetId));

        result.ErrorCode.Should().Be("NOT_FOUND");
        _action.Context.Should().BeNull();
    }

    [Fact]
    public async Task A_turned_off_widget_is_refused_and_nothing_runs()
    {
        Guid widgetId = await SeedAsync(Broadcaster, enabled: false);
        await using WidgetTestDbContext db = _database.NewContext();

        Result<WidgetActionOutcome> result = await Service(db).InvokeAsync(Request(widgetId));

        result.ErrorCode.Should().Be("FORBIDDEN");
        _action.Context.Should().BeNull();
    }

    [Fact]
    public async Task An_unknown_action_type_is_not_found()
    {
        Guid widgetId = await SeedAsync(Broadcaster);
        await using WidgetTestDbContext db = _database.NewContext();

        Result<WidgetActionOutcome> result = await Service(db)
            .InvokeAsync(Request(widgetId, "format_hard_drive"));

        result.ErrorCode.Should().Be("NOT_FOUND");
        _action.Context.Should().BeNull();
    }

    [Fact]
    public async Task A_widget_over_its_rate_limit_is_refused_and_nothing_runs()
    {
        Guid widgetId = await SeedAsync(Broadcaster);
        _rateLimiter
            .AcquireAsync(
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<TimeSpan>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(new RateLimitLease(false, 0, TimeSpan.FromSeconds(20)));
        await using WidgetTestDbContext db = _database.NewContext();

        Result<WidgetActionOutcome> result = await Service(db).InvokeAsync(Request(widgetId));

        result.ErrorCode.Should().Be("RATE_LIMITED");
        _action.Context.Should().BeNull();
    }

    [Fact]
    public async Task An_action_that_throws_comes_back_as_a_failed_run_with_the_reason()
    {
        Guid widgetId = await SeedAsync(Broadcaster);
        _action.Behavior = () => throw new InvalidOperationException("provider is down");
        await using WidgetTestDbContext db = _database.NewContext();

        Result<WidgetActionOutcome> result = await Service(db).InvokeAsync(Request(widgetId));

        result.IsSuccess.Should().BeTrue();
        result.Value.Succeeded.Should().BeFalse();
        result.Value.Error.Should().Be("provider is down");
    }

    [Fact]
    public async Task A_failed_action_publishes_exactly_one_failure_event_with_the_type_the_caller_and_the_error()
    {
        Guid widgetId = await SeedAsync(Broadcaster);
        _action.Behavior = () => ActionResult.Failure("OBS bridge did not answer");
        await using WidgetTestDbContext db = _database.NewContext();

        Result<WidgetActionOutcome> result = await Service(db).InvokeAsync(Request(widgetId));

        result.Value.Succeeded.Should().BeFalse();
        OwnerActionFailedEvent failed = _bus
            .Published.OfType<OwnerActionFailedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        failed.BroadcasterId.Should().Be(Broadcaster);
        failed.ActionType.Should().Be("tts_synthesize");
        failed.Caller.Should().Be("BSOD");
        failed.Source.Should().Be("widget");
        failed.Error.Should().Be("OBS bridge did not answer");
    }

    [Fact]
    public async Task A_failure_event_carries_the_error_code_the_action_reported_and_a_plain_failure_carries_none()
    {
        Guid widgetId = await SeedAsync(Broadcaster);
        _action.Behavior = () =>
            ActionResult.Failure(
                "No OBS bridge is connected for this channel.",
                "OBS_BRIDGE_OFFLINE"
            );
        await using WidgetTestDbContext db = _database.NewContext();
        await Service(db).InvokeAsync(Request(widgetId));

        _action.Behavior = () => ActionResult.Failure("provider is down");
        await Service(db).InvokeAsync(Request(widgetId));

        List<OwnerActionFailedEvent> failed = [.. _bus.Published.OfType<OwnerActionFailedEvent>()];
        failed.Select(f => f.ErrorCode).Should().Equal("OBS_BRIDGE_OFFLINE", null);
    }

    [Fact]
    public async Task An_action_that_throws_also_publishes_a_failure_event_with_the_reason()
    {
        Guid widgetId = await SeedAsync(Broadcaster);
        _action.Behavior = () => throw new InvalidOperationException("provider is down");
        await using WidgetTestDbContext db = _database.NewContext();

        await Service(db).InvokeAsync(Request(widgetId));

        _bus.Published.OfType<OwnerActionFailedEvent>()
            .Should()
            .ContainSingle()
            .Which.Error.Should()
            .Be("provider is down");
    }

    [Fact]
    public async Task A_successful_action_and_a_refused_run_publish_no_failure_event()
    {
        Guid widgetId = await SeedAsync(Broadcaster);
        await using WidgetTestDbContext db = _database.NewContext();
        await Service(db).InvokeAsync(Request(widgetId));

        _authorization
            .AuthorizeActionAsync(
                Owner,
                Broadcaster,
                "pipelines:write",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(false));
        await Service(db).InvokeAsync(Request(widgetId));
        await Service(db).InvokeAsync(Request(widgetId, "no_such_action"));

        _bus.Published.OfType<OwnerActionFailedEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task An_action_that_only_works_inside_a_pipeline_reports_that_instead_of_succeeding()
    {
        Guid widgetId = await SeedAsync(Broadcaster);
        _action.Behavior = () => ActionResult.Suspend();
        await using WidgetTestDbContext db = _database.NewContext();

        Result<WidgetActionOutcome> result = await Service(db).InvokeAsync(Request(widgetId));

        result.Value.Succeeded.Should().BeFalse();
        result.Value.Error.Should().Contain("only run inside a pipeline");
    }

    private static WidgetActionService ClaimService(
        WidgetTestDbContext db,
        FakeTimeProvider clock
    ) =>
        new(
            db,
            Substitute.For<IOwnerActionService>(),
            new InMemoryRateLimiterPartitionStore(clock)
        );

    [Fact]
    public async Task Only_the_first_copy_of_a_widget_wins_a_claim_until_the_window_ends()
    {
        Guid widgetId = await SeedAsync(Broadcaster);
        Guid otherWidgetId = await SeedAsync(Broadcaster);
        FakeTimeProvider clock = new();
        await using WidgetTestDbContext db = _database.NewContext();
        WidgetActionService service = ClaimService(db, clock);

        Result<bool> first = await service.ClaimAsync(Broadcaster, widgetId, "redemption:r-1");
        Result<bool> second = await service.ClaimAsync(Broadcaster, widgetId, "redemption:r-1");
        Result<bool> otherKey = await service.ClaimAsync(Broadcaster, widgetId, "redemption:r-2");
        Result<bool> otherWidget = await service.ClaimAsync(
            Broadcaster,
            otherWidgetId,
            "redemption:r-1"
        );
        clock.Advance(TimeSpan.FromMinutes(11));
        Result<bool> afterWindow = await service.ClaimAsync(
            Broadcaster,
            widgetId,
            "redemption:r-1"
        );

        first.Value.Should().BeTrue();
        second.Value.Should().BeFalse();
        otherKey.Value.Should().BeTrue();
        otherWidget.Value.Should().BeTrue();
        afterWindow.Value.Should().BeTrue();
    }

    [Fact]
    public async Task A_claim_for_another_channels_widget_is_not_found_and_takes_no_permit()
    {
        Guid foreignWidgetId = await SeedAsync(OtherBroadcaster);
        await using WidgetTestDbContext db = _database.NewContext();

        Result<bool> result = await Service(db)
            .ClaimAsync(Broadcaster, foreignWidgetId, "redemption:r-1");

        result.ErrorCode.Should().Be("NOT_FOUND");
        await _rateLimiter
            .DidNotReceive()
            .AcquireAsync(
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<TimeSpan>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task An_empty_claim_key_is_refused(string key)
    {
        Guid widgetId = await SeedAsync(Broadcaster);
        await using WidgetTestDbContext db = _database.NewContext();

        Result<bool> result = await Service(db).ClaimAsync(Broadcaster, widgetId, key);

        result.ErrorCode.Should().Be("VALIDATION_FAILED");
    }

    [Fact]
    public async Task An_over_long_claim_key_is_refused()
    {
        Guid widgetId = await SeedAsync(Broadcaster);
        await using WidgetTestDbContext db = _database.NewContext();

        Result<bool> result = await Service(db)
            .ClaimAsync(Broadcaster, widgetId, new string('k', 201));

        result.ErrorCode.Should().Be("VALIDATION_FAILED");
    }
}
