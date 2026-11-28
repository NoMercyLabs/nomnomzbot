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

using System.Runtime.CompilerServices;
using System.Text.Json;
using FluentAssertions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Tests.Platform.Pipeline;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// Proves a pipeline action needs the same permission however it is reached: as one action, nested in a graph,
/// through <c>run_pipeline</c>, or through a parameter. With no signed-in caller only moderator rights pass.
/// </summary>
public sealed class ActionPermissionGuardTests
{
    private static readonly Guid Channel = Guid.Parse("0192d000-0000-7000-8000-0000000000a1");
    private static readonly Guid User = Guid.Parse("0192d000-0000-7000-8000-0000000000a2");
    private static readonly Guid Target = Guid.Parse("0192d000-0000-7000-8000-0000000000a3");

    private readonly PipelineTestRunDbContext _db = PipelineTestRunDbContext.New();
    private readonly IActionAuthorizationService _authorization =
        Substitute.For<IActionAuthorizationService>();
    private readonly ActionPermissionGuard _sut;

    public ActionPermissionGuardTests()
    {
        _authorization
            .AuthorizeActionAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(false));
        _authorization
            .GetEffectiveLevelAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(ManagementRole.Editor.ToLevel()));
        _sut = new(_db, _authorization);
    }

    [Theory]
    [InlineData("""{"steps":[{"action":{"type":"start_raid"}}]}""")]
    [InlineData("""{"steps":[{"type":"if","then":[{"action":{"type":"start_raid"}}]}]}""")]
    [InlineData("""{"steps":[{"type":"random","branches":[[{"type":"start_raid"}]]}]}""")]
    public async Task A_restricted_step_is_found_at_any_depth(string graph)
    {
        Result result = await _sut.CheckGraphAsync(Channel, User, graph);

        result.ErrorCode.Should().Be("FORBIDDEN");
        result.ErrorMessage.Should().Contain("start_raid").And.Contain("live-ops:raids:write");
    }

    [Fact]
    public async Task A_restricted_step_in_a_run_pipeline_target_is_found()
    {
        _db.Pipelines.Add(
            new()
            {
                Id = Target,
                BroadcasterId = Channel,
                Name = "target",
                GraphJsonCache = """{"steps":[{"action":{"type":"send_whisper"}}]}""",
            }
        );
        await _db.SaveChangesAsync();

        Result result = await _sut.CheckGraphAsync(
            Channel,
            User,
            $$$"""{"steps":[{"action":{"type":"run_pipeline","pipeline":"{{{Target}}}"}}]}"""
        );

        result.ErrorCode.Should().Be("FORBIDDEN");
        result.ErrorMessage.Should().Contain("chat:whisper:send");
    }

    [Fact]
    public async Task Pipelines_that_run_each_other_do_not_loop()
    {
        string graph =
            $$$"""{"steps":[{"action":{"type":"run_pipeline","pipeline":"{{{Target}}}"}}]}""";
        _db.Pipelines.Add(
            new()
            {
                Id = Target,
                BroadcasterId = Channel,
                Name = "self",
                GraphJsonCache = graph,
            }
        );
        await _db.SaveChangesAsync();

        Result result = await _sut.CheckGraphAsync(Channel, User, graph)
            .WaitAsync(TimeSpan.FromSeconds(10));

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
    }

    [Fact]
    public async Task A_restricted_action_that_is_scheduled_is_found()
    {
        Result result = await _sut.CheckGraphAsync(
            Channel,
            User,
            """{"steps":[{"action":{"type":"schedule_pipeline","action_type":"set_stream_info","action_params":{"labels_on":"x"},"delay_seconds":5}}]}"""
        );

        result.ErrorCode.Should().Be("FORBIDDEN");
        result.ErrorMessage.Should().Contain("channel:ccl:write");
    }

    [Fact]
    public async Task A_restricted_step_in_a_pipeline_scheduled_by_name_is_found()
    {
        AddRaidPipeline(Target, "Go Raid");
        await _db.SaveChangesAsync();

        Result result = await _sut.CheckGraphAsync(
            Channel,
            User,
            """{"steps":[{"action":{"type":"schedule_pipeline","pipeline":" go raid ","delay_seconds":5}}]}"""
        );

        result.ErrorCode.Should().Be("FORBIDDEN");
        result.ErrorMessage.Should().Contain("live-ops:raids:write");
    }

    [Theory]
    [InlineData("pipeline")]
    [InlineData("action")]
    [InlineData("command")]
    public async Task A_restricted_step_behind_a_scheduled_command_is_found(string binding)
    {
        AddRaidPipeline(Target, "raid");
        Command direct = NewCommand("direct");
        if (binding == "action")
            direct.SetBindingTarget(new(BindingTargetKind.Action, ActionType: "start_raid"));
        else
            direct.PipelineId = Target;
        _db.Commands.Add(direct);
        if (binding == "command")
        {
            Command outer = NewCommand("outer");
            outer.SetBindingTarget(new(BindingTargetKind.Command, direct.Id.ToString()));
            _db.Commands.Add(outer);
        }
        await _db.SaveChangesAsync();
        string name = binding == "command" ? "outer" : "direct";

        Result result = await _sut.CheckGraphAsync(
            Channel,
            User,
            $$$"""{"steps":[{"action":{"type":"schedule_pipeline","command":"!{{{name}}}","delay_seconds":5}}]}"""
        );

        result.ErrorCode.Should().Be("FORBIDDEN");
        result.ErrorMessage.Should().Contain("live-ops:raids:write");
    }

    private void AddRaidPipeline(Guid id, string name) =>
        _db.Pipelines.Add(
            new()
            {
                Id = id,
                BroadcasterId = Channel,
                Name = name,
                GraphJsonCache = """{"steps":[{"action":{"type":"start_raid"}}]}""",
            }
        );

    private static Command NewCommand(string name) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = Channel,
            Name = name,
            NameNormalized = name,
        };

    [Fact]
    public async Task A_graph_that_cannot_be_read_is_refused()
    {
        Result result = await _sut.CheckGraphAsync(Channel, User, "{\"steps\":[");

        result.ErrorCode.Should().Be("VALIDATION_FAILED");
    }

    [Theory]
    [InlineData("labels_on", "channel:ccl:write")]
    [InlineData("labels_off", "channel:ccl:write")]
    [InlineData("branded_content", "channel:brandedcontent:write")]
    public async Task A_restricted_parameter_needs_its_own_permission(string parameter, string key)
    {
        Result result = await _sut.CheckActionAsync(
            Channel,
            User,
            "set_stream_info",
            new Dictionary<string, JsonElement>
            {
                [parameter] = JsonSerializer.SerializeToElement("x"),
            }
        );

        result.ErrorCode.Should().Be("FORBIDDEN");
        result.ErrorMessage.Should().Contain(key);
    }

    [Fact]
    public async Task An_unused_restricted_parameter_asks_for_nothing()
    {
        Result result = await _sut.CheckActionAsync(
            Channel,
            User,
            "set_stream_info",
            new Dictionary<string, JsonElement>
            {
                ["title"] = JsonSerializer.SerializeToElement("Hello"),
                ["labels_on"] = JsonSerializer.SerializeToElement(""),
            }
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        _authorization.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task A_signed_in_caller_who_holds_the_permission_passes()
    {
        _authorization
            .AuthorizeActionAsync(
                User,
                Channel,
                "live-ops:raids:write",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(true));

        Result result = await _sut.CheckActionAsync(Channel, User, "start_raid", null);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
    }

    [Theory]
    [InlineData(ManagementRole.Moderator, true)]
    [InlineData(ManagementRole.LeadModerator, false)]
    [InlineData(ManagementRole.Broadcaster, false)]
    public async Task With_no_signed_in_caller_only_moderator_rights_pass(
        ManagementRole required,
        bool allowed
    )
    {
        _authorization
            .GetEffectiveLevelAsync(Channel, "chat:whisper:send", Arg.Any<CancellationToken>())
            .Returns(Result.Success(required.ToLevel()));

        Result result = await _sut.CheckActionAsync(Channel, null, "send_whisper", null);

        result.IsSuccess.Should().Be(allowed);
    }

    // A new action that nobody sorted would be open to every moderator without a decision.
    [Fact]
    public void Every_registered_action_is_sorted_into_exactly_one_list()
    {
        List<string> types =
        [
            .. typeof(ActionPermissionGuard)
                .Assembly.GetTypes()
                .Where(t =>
                    t is { IsClass: true, IsAbstract: false }
                    && typeof(ICommandAction).IsAssignableFrom(t)
                    // The dry-run wrapper has no type of its own; it takes the wrapped action's.
                    && t != typeof(CapturingCommandAction)
                )
                .Select(t => ((ICommandAction)RuntimeHelpers.GetUninitializedObject(t)).ActionType),
        ];

        types.Should().HaveCountGreaterThan(100);
        List<string> unsorted =
        [
            .. types.Where(t =>
                ActionPermissionKeys.ByAction.ContainsKey(t)
                == ActionPermissionKeys.OpenToModerators.Contains(t)
            ),
        ];
        unsorted.Should().BeEmpty();
        ActionPermissionKeys
            .ByAction.Keys.Concat(ActionPermissionKeys.OpenToModerators)
            .Except(types, StringComparer.OrdinalIgnoreCase)
            .Should()
            .BeEmpty();
    }
}
