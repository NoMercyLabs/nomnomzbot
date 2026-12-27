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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.CustomCode.Entities;
using NomNomzBot.Infrastructure.CustomCode;
using NomNomzBot.Infrastructure.CustomCode.Jint;
using NomNomzBot.Infrastructure.Tests.Consequences;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Widgets.Bundling;
using NSubstitute;
using CommandEntity = NomNomzBot.Domain.Commands.Entities.Command;
using TimerEntity = NomNomzBot.Domain.Commands.Entities.Timer;

namespace NomNomzBot.Infrastructure.Tests.CustomCode;

/// <summary>
/// A code script that something still runs cannot be deleted: that command or timer would fail at run time
/// with "Script not found". The refusal names each user and leaves the script in place.
/// </summary>
public sealed class CodeScriptServiceDeleteGuardTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000f501");

    private static async Task<Guid> SeedScriptAsync(BlastRadiusSqliteTestDatabase database)
    {
        await using BlastRadiusTestDbContext db = database.NewContext();
        CodeScript script = new() { BroadcasterId = Channel, Name = "lucky" };
        db.CodeScripts.Add(script);
        await db.SaveChangesAsync();
        return script.Id;
    }

    private static CodeScriptService Build(BlastRadiusTestDbContext db)
    {
        ICurrentTenantService tenant = Substitute.For<ICurrentTenantService>();
        tenant.BroadcasterId.Returns(Channel);
        return new(
            db,
            tenant,
            new JintScriptExecutor(),
            ScriptBundlers.Real(),
            new RecordingEventBus(),
            TimeProvider.System,
            new WidgetDependencyAllowlist(),
            new ScriptBudget(),
            ScriptBundlers.Stripper()
        );
    }

    [Fact]
    public async Task A_script_a_command_runs_is_not_deleted_and_the_refusal_names_the_command()
    {
        using BlastRadiusSqliteTestDatabase database = BlastRadiusSqliteTestDatabase.Open();
        Guid scriptId = await SeedScriptAsync(database);
        await using BlastRadiusTestDbContext db = database.NewContext();
        db.Commands.Add(
            new CommandEntity
            {
                BroadcasterId = Channel,
                Name = "luckyfeather",
                NameNormalized = "luckyfeather",
                Tier = "code",
                CodeScriptId = scriptId,
            }
        );
        await db.SaveChangesAsync();

        Result deleted = await Build(db).DeleteAsync(scriptId);

        deleted.IsFailure.Should().BeTrue();
        deleted.ErrorCode.Should().Be("CODE_SCRIPT_IN_USE");
        deleted.ErrorMessage.Should().Contain("luckyfeather");
        (await db.CodeScripts.IgnoreQueryFilters().SingleAsync(s => s.Id == scriptId))
            .DeletedAt.Should()
            .BeNull("a refused delete leaves the script alone");
    }

    [Fact]
    public async Task A_script_a_timer_reaches_through_a_pipeline_is_not_deleted_and_the_timer_is_named()
    {
        using BlastRadiusSqliteTestDatabase database = BlastRadiusSqliteTestDatabase.Open();
        Guid scriptId = await SeedScriptAsync(database);
        await using BlastRadiusTestDbContext db = database.NewContext();
        // The pipeline row points at its channel, and SQLite checks that key.
        db.Channels.Add(
            new()
            {
                Id = Channel,
                OwnerUserId = Guid.CreateVersion7(),
                TwitchChannelId = "123",
                Name = "streamer",
                NameNormalized = "streamer",
                OverlayToken = "overlay-token",
            }
        );
        Pipeline pipeline = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = Channel,
            Name = "Hydrate flow",
        };
        db.Pipelines.Add(pipeline);
        // The editor stores the script only in the step's config, not in its own column.
        db.PipelineSteps.Add(
            new PipelineStep
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Channel,
                PipelineId = pipeline.Id,
                ActionType = "run_code",
                ConfigJson = $$"""{"type":"run_code","code_script_id":"{{scriptId}}"}""",
                Order = 0,
            }
        );
        db.Timers.Add(
            new TimerEntity
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Channel,
                Name = "Drink water",
                PipelineId = pipeline.Id,
            }
        );
        await db.SaveChangesAsync();

        Result deleted = await Build(db).DeleteAsync(scriptId);

        deleted.ErrorCode.Should().Be("CODE_SCRIPT_IN_USE");
        deleted.ErrorMessage.Should().Contain("Drink water").And.Contain("Hydrate flow");
    }

    [Fact]
    public async Task A_script_no_command_runs_is_deleted()
    {
        using BlastRadiusSqliteTestDatabase database = BlastRadiusSqliteTestDatabase.Open();
        Guid scriptId = await SeedScriptAsync(database);
        await using BlastRadiusTestDbContext db = database.NewContext();

        Result deleted = await Build(db).DeleteAsync(scriptId);

        deleted.IsSuccess.Should().BeTrue();
        (await db.CodeScripts.IgnoreQueryFilters().SingleAsync(s => s.Id == scriptId))
            .DeletedAt.Should()
            .NotBeNull("the delete went through");
    }
}
