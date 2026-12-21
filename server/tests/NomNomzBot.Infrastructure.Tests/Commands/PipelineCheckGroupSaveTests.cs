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
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Platform.Templating;
using NomNomzBot.Infrastructure.Tests.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform.Pipeline;
using NSubstitute;
using PipelineEntity = NomNomzBot.Domain.Commands.Entities.Pipeline;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// PE-03. A check made in the editor is a group: "any" or "all" over a list of rules. Saving and
/// loading keeps every rule; a NEW check with no rules is refused; an old If with no check at all
/// still saves.
/// </summary>
public sealed class PipelineCheckGroupSaveTests
{
    private static readonly Guid Broadcaster = Guid.Parse("0192a000-0000-7000-8000-0000000c0a03");

    private sealed class FakeAction : ICommandAction
    {
        public required string ActionType { get; init; }

        public LocalizedText Category => new("pipeline.category.test_fixture");
        public LocalizedText Description => new("pipeline.test_fixture.description");

        public Task<ActionResult> ExecuteAsync(
            PipelineExecutionContext ctx,
            ActionDefinition action
        ) => Task.FromResult(ActionResult.Success());
    }

    private static (PipelineService Service, PipelineTestRunDbContext Db) Build()
    {
        PipelineTestRunDbContext db = PipelineTestRunDbContext.New();
        CommandConfigValidator validator = new(
            [new FakeAction { ActionType = "send_message" }],
            new TemplateHelperValidator()
        );
        return (
            new(
                db,
                new PassThroughUnitOfWork(),
                Substitute.For<IEventBus>(),
                validator,
                Substitute.For<IChannelRegistry>(),
                Substitute.For<IOverlayPresenceRegistry>()
            ),
            db
        );
    }

    private static JsonElement IfGraph(object? condition) =>
        JsonSerializer.SerializeToElement(
            new
            {
                steps = new object[]
                {
                    new
                    {
                        id = "if-1",
                        block_kind = "if",
                        action = new { type = "block" },
                        condition,
                    },
                    new
                    {
                        id = "yes-1",
                        parent_step_id = "if-1",
                        branch = "then",
                        action = new { type = "send_message", message = "yes" },
                    },
                },
            }
        );

    private static Task<Result<PipelineDto>> SaveAsync(
        PipelineService service,
        object? condition
    ) =>
        service.CreateAsync(
            Broadcaster.ToString(),
            new()
            {
                Name = "check",
                TriggerKind = "command",
                IsEnabled = true,
                GraphJsonCache = IfGraph(condition),
            }
        );

    [Fact]
    public async Task A_two_rule_any_check_saves_and_loads_with_the_same_rules()
    {
        (PipelineService service, PipelineTestRunDbContext db) = Build();

        Result<PipelineDto> created = await SaveAsync(
            service,
            new
            {
                type = "group",
                match = "any",
                rules = new object[]
                {
                    new { type = "user_role", min_role = "moderator" },
                    new
                    {
                        type = "comparison",
                        left = "{{viewer_count}}",
                        @operator = "gt",
                        right = "10",
                    },
                },
            }
        );
        created.IsSuccess.Should().BeTrue(created.ErrorMessage);

        // Load from the stored rows only, never the cache.
        PipelineEntity entity = await db.Pipelines.SingleAsync(p => p.Id == created.Value.Id);
        entity.GraphJsonCache = null;
        await db.SaveChangesAsync();

        Result<PipelineDto> loaded = await service.GetAsync(
            Broadcaster.ToString(),
            created.Value.Id
        );
        loaded.IsSuccess.Should().BeTrue(loaded.ErrorMessage);

        JsonElement ifStep = loaded
            .Value.GraphJsonCache!.Value.GetProperty("steps")
            .EnumerateArray()
            .Single(s =>
                s.TryGetProperty("block_kind", out JsonElement kind) && kind.GetString() == "if"
            );
        JsonElement check = ifStep.GetProperty("condition");
        check.GetProperty("type").GetString().Should().Be("group");
        check.GetProperty("match").GetString().Should().Be("any");

        JsonElement[] rules = [.. check.GetProperty("rules").EnumerateArray()];
        rules.Should().HaveCount(2);
        rules[0].GetProperty("type").GetString().Should().Be("user_role");
        rules[0].GetProperty("min_role").GetString().Should().Be("moderator");
        rules[1].GetProperty("type").GetString().Should().Be("comparison");
        rules[1].GetProperty("left").GetString().Should().Be("{{viewer_count}}");
        rules[1].GetProperty("operator").GetString().Should().Be("gt");
        rules[1].GetProperty("right").GetString().Should().Be("10");
    }

    [Fact]
    public async Task A_new_check_with_no_rules_is_refused_and_nothing_is_stored()
    {
        (PipelineService service, PipelineTestRunDbContext db) = Build();

        Result<PipelineDto> created = await SaveAsync(
            service,
            new
            {
                type = "group",
                match = "all",
                rules = Array.Empty<object>(),
            }
        );

        created.IsSuccess.Should().BeFalse();
        created.ErrorCode.Should().Be("EMPTY_CHECK");
        (await db.Pipelines.CountAsync()).Should().Be(0);
        (await db.PipelineStepConditions.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task An_old_if_with_no_check_still_saves_without_a_condition_row()
    {
        (PipelineService service, PipelineTestRunDbContext db) = Build();

        Result<PipelineDto> created = await SaveAsync(service, null);

        created.IsSuccess.Should().BeTrue(created.ErrorMessage);
        (await db.PipelineSteps.CountAsync(s => s.BlockKind == "if")).Should().Be(1);
        (await db.PipelineStepConditions.CountAsync()).Should().Be(0);
    }
}
