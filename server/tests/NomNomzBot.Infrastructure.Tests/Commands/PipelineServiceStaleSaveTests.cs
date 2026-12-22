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
/// PE-23. A save names the version it was built on; when someone else saved after that, the save is
/// refused with CONCURRENCY_CONFLICT and their steps stay, so the editor can ask: keep mine, or load theirs.
/// </summary>
public sealed class PipelineServiceStaleSaveTests
{
    private static readonly Guid Broadcaster = Guid.Parse("0192a000-0000-7000-8000-0000000c2300");
    private static readonly DateTime Loaded = new(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);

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

    private static JsonElement Graph(string message) =>
        JsonSerializer.SerializeToElement(
            new { steps = new object[] { new { action = new { type = "send_message", message } } } }
        );

    // A pipeline whose saved version is stamped at the given time, as the audit interceptor does on a save.
    private static async Task<Guid> SeedAsync(
        PipelineService service,
        PipelineTestRunDbContext db,
        DateTime savedAt
    )
    {
        Result<PipelineDto> created = await service.CreateAsync(
            Broadcaster.ToString(),
            new()
            {
                Name = "shared",
                TriggerKind = "command",
                IsEnabled = true,
                GraphJsonCache = Graph("theirs"),
            }
        );
        created.IsSuccess.Should().BeTrue(created.ErrorMessage);

        PipelineEntity entity = await db.Pipelines.SingleAsync(p => p.Id == created.Value.Id);
        entity.UpdatedAt = savedAt;
        await db.SaveChangesAsync();

        return entity.Id;
    }

    private static async Task<string> SavedMessageAsync(PipelineTestRunDbContext db, Guid id)
    {
        PipelineEntity entity = await db.Pipelines.AsNoTracking().SingleAsync(p => p.Id == id);
        return JsonDocument
            .Parse(entity.GraphJsonCache!)
            .RootElement.GetProperty("steps")[0]
            .GetProperty("action")
            .GetProperty("message")
            .GetString()!;
    }

    [Fact]
    public async Task A_save_built_on_an_older_version_is_refused_and_their_steps_stay()
    {
        (PipelineService service, PipelineTestRunDbContext db) = Build();
        Guid id = await SeedAsync(service, db, Loaded.AddMinutes(1));

        Result<PipelineDto> saved = await service.UpdateAsync(
            Broadcaster.ToString(),
            id,
            new() { GraphJsonCache = Graph("mine"), ExpectedUpdatedAt = Loaded }
        );

        saved.IsFailure.Should().BeTrue();
        saved.ErrorCode.Should().Be("CONCURRENCY_CONFLICT");
        (await SavedMessageAsync(db, id)).Should().Be("theirs");
    }

    [Fact]
    public async Task A_save_built_on_the_saved_version_is_written()
    {
        (PipelineService service, PipelineTestRunDbContext db) = Build();
        DateTime savedAt = Loaded.AddTicks(4_321);
        Guid id = await SeedAsync(service, db, savedAt);

        // The browser reads the time to the millisecond, so a sub-millisecond difference is the same version.
        Result<PipelineDto> saved = await service.UpdateAsync(
            Broadcaster.ToString(),
            id,
            new() { GraphJsonCache = Graph("mine"), ExpectedUpdatedAt = Loaded }
        );

        saved.IsSuccess.Should().BeTrue(saved.ErrorMessage);
        (await SavedMessageAsync(db, id)).Should().Be("mine");
    }

    [Fact]
    public async Task A_save_that_names_no_version_is_written_for_older_clients()
    {
        (PipelineService service, PipelineTestRunDbContext db) = Build();
        Guid id = await SeedAsync(service, db, Loaded.AddMinutes(1));

        Result<PipelineDto> saved = await service.UpdateAsync(
            Broadcaster.ToString(),
            id,
            new() { GraphJsonCache = Graph("mine") }
        );

        saved.IsSuccess.Should().BeTrue(saved.ErrorMessage);
        (await SavedMessageAsync(db, id)).Should().Be("mine");
    }
}
