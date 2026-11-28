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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// Binding something to a trigger runs its actions later, so setting a binding needs the permission of every
/// action it reaches. Proven for each request surface: a refusal stores nothing, an allowed caller saves, and
/// an unchanged binding still saves.
/// </summary>
public sealed class BindingPermissionTests
{
    private static readonly Guid Caller = Guid.Parse("0192b000-0000-7000-8000-0000000000d1");
    private static readonly Guid Restricted = Guid.Parse("0192b000-0000-7000-8000-0000000000d2");
    private static readonly Guid Free = Guid.Parse("0192b000-0000-7000-8000-0000000000d3");
    private static readonly Guid RowsOnly = Guid.Parse("0192b000-0000-7000-8000-0000000000d4");
    private static Guid Channel => BindingPermissionSurfaces.Channel;

    private readonly AuthDbContext _db = AuthTestBuilder.NewContext();
    private readonly IActionAuthorizationService _authorization =
        Substitute.For<IActionAuthorizationService>();
    private readonly ICurrentUserService _user = Substitute.For<ICurrentUserService>();

    public BindingPermissionTests()
    {
        _user.UserId.Returns(Caller.ToString());
        Allow(false);
        _authorization
            .GetEffectiveLevelAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(ManagementRole.Editor.ToLevel()));

        AddPipeline(Restricted, "raid", """{"steps":[{"action":{"type":"start_raid"}}]}""");
        AddPipeline(Free, "free", """{"steps":[{"action":{"type":"send_message"}}]}""");
        AddPipeline(RowsOnly, "rows-only", null);
        _db.PipelineSteps.Add(
            new()
            {
                Id = Guid.NewGuid(),
                BroadcasterId = Channel,
                PipelineId = RowsOnly,
                ActionType = "start_raid",
                ConfigJson = """{"type":"start_raid"}""",
            }
        );
        _db.SaveChanges();
    }

    private void AddPipeline(Guid id, string name, string? graph) =>
        _db.Pipelines.Add(
            new()
            {
                Id = id,
                BroadcasterId = Channel,
                Name = name,
                GraphJsonCache = graph,
            }
        );

    private void Allow(bool allowed) =>
        _authorization
            .AuthorizeActionAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(allowed));

    private BindingSurface Surface(string name) =>
        BindingPermissionSurfaces.For(
            name,
            _db,
            new ActionPermissionGuard(_db, _authorization),
            _user
        );

    private static BindingTarget PipelineTarget(Guid id) =>
        new(BindingTargetKind.Pipeline, id.ToString());

    private static Task<Result> Send(
        Func<BindingTarget?, Guid?, Task<Result>> call,
        string field,
        Guid id
    ) => field == "target" ? call(PipelineTarget(id), null) : call(null, id);

    public static TheoryData<string, string> Paths()
    {
        TheoryData<string, string> data = [];
        foreach (
            string surface in (string[])
                [
                    "command",
                    "timer",
                    "event-response",
                    "reward",
                    "chat-trigger",
                    "catalog",
                    "webhook",
                    "giveaway",
                ]
        )
        {
            data.Add(surface, "target");
            data.Add(surface, "legacy");
        }
        data.Add("chat-filter", "target");
        return data;
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task Create_with_a_restricted_binding_is_refused_and_stores_nothing(
        string surface,
        string field
    )
    {
        BindingSurface sut = Surface(surface);

        Result result = await Send(sut.Create, field, Restricted);

        result.ErrorCode.Should().Be("FORBIDDEN");
        (await sut.StoredBindings()).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task Changing_to_a_restricted_binding_is_refused_and_the_row_keeps_its_binding(
        string surface,
        string field
    )
    {
        BindingSurface sut = Surface(surface);
        await sut.SeedBoundRow(Free);

        Result result = await Send(sut.Update, field, Restricted);

        result.ErrorCode.Should().Be("FORBIDDEN");
        // A later save in the same request must not carry a half-applied change.
        await _db.SaveChangesAsync();
        (await sut.StoredBindings()).Should().Equal(Free.ToString());
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task An_allowed_caller_saves_a_restricted_binding(string surface, string field)
    {
        BindingSurface sut = Surface(surface);
        await sut.SeedBoundRow(Free);
        Allow(true);

        Result result = await Send(sut.Update, field, Restricted);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        (await sut.StoredBindings()).Should().Equal(Restricted.ToString());
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task An_unchanged_restricted_binding_still_saves(string surface, string field)
    {
        BindingSurface sut = Surface(surface);
        await sut.SeedBoundRow(Restricted);

        Result result = await Send(sut.Update, field, Restricted);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        (await sut.StoredBindings()).Should().Equal(Restricted.ToString());
    }

    [Fact]
    public async Task A_pipeline_that_only_has_step_rows_is_checked_too()
    {
        BindingSurface sut = Surface("timer");

        Result result = await sut.Create(PipelineTarget(RowsOnly), null);

        result.ErrorCode.Should().Be("FORBIDDEN");
        (await sut.StoredBindings()).Should().BeEmpty();
    }

    [Fact]
    public async Task An_action_target_and_a_command_that_reaches_it_are_refused()
    {
        BindingTarget raid = new(BindingTargetKind.Action, null, "start_raid");
        Guid commandId = Guid.NewGuid();
        _db.Commands.Add(
            new()
            {
                Id = commandId,
                BroadcasterId = Channel,
                Name = "go",
                NameNormalized = "go",
                Tier = "pipeline",
                PipelineId = Restricted,
            }
        );
        await _db.SaveChangesAsync();
        BindingSurface sut = Surface("timer");

        Result action = await sut.Create(raid, null);
        Result command = await sut.Create(
            new(BindingTargetKind.Command, commandId.ToString()),
            null
        );

        action.ErrorCode.Should().Be("FORBIDDEN");
        command.ErrorCode.Should().Be("FORBIDDEN");
        (await sut.StoredBindings()).Should().BeEmpty();
    }

    [Fact]
    public async Task New_parameters_on_the_same_action_are_a_changed_binding()
    {
        BindingSurface sut = Surface("timer");
        await sut.SeedBoundRow(Free);
        Allow(true);
        BindingTarget Raid(string who) =>
            new(
                BindingTargetKind.Action,
                null,
                "start_raid",
                new Dictionary<string, JsonElement>
                {
                    ["user"] = JsonSerializer.SerializeToElement(who),
                }
            );
        (await sut.Update(Raid("first"), null)).IsSuccess.Should().BeTrue();
        Allow(false);

        Result same = await sut.Update(Raid("first"), null);
        Result changed = await sut.Update(Raid("second"), null);

        same.IsSuccess.Should().BeTrue(same.ErrorMessage);
        changed.ErrorCode.Should().Be("FORBIDDEN");
        (await _db.Timers.AsNoTracking().SingleAsync())
            .GetBindingTarget()!
            .Params!["user"]
            .GetString()
            .Should()
            .Be("first");
    }

    [Fact]
    public async Task With_no_signed_in_caller_only_moderator_actions_bind()
    {
        _user.UserId.Returns((string?)null);
        Allow(true);
        BindingSurface sut = Surface("timer");

        Result restricted = await sut.Create(PipelineTarget(Restricted), null);

        restricted.ErrorCode.Should().Be("FORBIDDEN");
        (await sut.StoredBindings()).Should().BeEmpty();

        Result free = await sut.Create(PipelineTarget(Free), null);

        free.IsSuccess.Should().BeTrue(free.ErrorMessage);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_automation_token_cannot_allow_a_restricted_pipeline(bool legacy)
    {
        CreateAutomationTokenRequest request = new()
        {
            Name = "deck",
            Scopes = ["invoke"],
            AllowedPipelineIds = legacy ? [Restricted] : null,
            AllowedTargets = legacy ? null : [new("pipeline", Restricted.ToString())],
        };

        Result<IssuedAutomationTokenDto> result = await BindingPermissionSurfaces
            .Tokens(_db, new ActionPermissionGuard(_db, _authorization), _user)
            .CreateAsync(Channel, Caller, request);

        result.ErrorCode.Should().Be("FORBIDDEN");
        (await _db.AutomationApiTokens.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Runtime_scheduling_of_a_saved_pipeline_needs_no_permission()
    {
        _user.UserId.Returns((string?)null);
        ScheduledPipelineService sut = new(
            _db,
            Substitute.For<IScheduledPipelineDispatcher>(),
            TimeProvider.System,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ScheduledPipelineService>.Instance
        );

        Result<ScheduledPipelineTaskDto> result = await sut.ScheduleTargetAsync(
            Channel,
            PipelineTarget(Restricted),
            60,
            new Dictionary<string, string>(),
            "viewer-1",
            "Viewer"
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        (await _db.ScheduledPipelineTasks.CountAsync()).Should().Be(1);
    }
}
