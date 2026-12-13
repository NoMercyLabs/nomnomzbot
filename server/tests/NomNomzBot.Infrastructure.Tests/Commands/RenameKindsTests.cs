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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.CustomCode.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.CustomCode;
using NomNomzBot.Infrastructure.CustomCode.Jint;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Platform.Templating;
using NomNomzBot.Infrastructure.Tests.CustomCode;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Widgets.Bundling;
using NSubstitute;
using DomainTimer = NomNomzBot.Domain.Commands.Entities.Timer;
using PipelineEntity = NomNomzBot.Domain.Commands.Entities.Pipeline;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// S-RENAME-EVERYWHERE. A rename keeps the id, stores the name as typed (trimmed), and refuses an empty name, a
/// name that is too long, and a name another item of the same kind in the channel already holds.
/// </summary>
public sealed class RenameKindsTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000f601");

    private static TimerManagementService BuildTimers(CommandsTestDbContext db) =>
        new(
            db,
            new RecordingEventBus(),
            Billing.TestQuota.Unlimited(),
            new TemplateHelperValidator()
        );

    private static PipelineService BuildPipelines(CommandsTestDbContext db) =>
        new(
            db,
            new Persistence.PassThroughUnitOfWork(),
            Substitute.For<IEventBus>(),
            new CommandConfigValidator([], new TemplateHelperValidator()),
            Substitute.For<IChannelRegistry>(),
            Substitute.For<IOverlayPresenceRegistry>()
        );

    private static CodeScriptService BuildScripts(CommandsTestDbContext db)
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

    private static async Task<TimerDto> AddTimerAsync(TimerManagementService sut, string name) =>
        (
            await sut.CreateAsync(
                Channel.ToString(),
                new CreateTimerDto { Name = name, Messages = [] }
            )
        ).Value;

    [Fact]
    public async Task A_timer_rename_stores_the_trimmed_name_and_keeps_the_id()
    {
        CommandsTestDbContext db = CommandsTestDbContext.New();
        TimerManagementService sut = BuildTimers(db);
        TimerDto timer = await AddTimerAsync(sut, "hydrate");

        Result<TimerDto> renamed = await sut.UpdateAsync(
            Channel.ToString(),
            timer.Id,
            new UpdateTimerDto { Name = "  drink water  " }
        );

        renamed.IsSuccess.Should().BeTrue();
        renamed.Value.Id.Should().Be(timer.Id);
        renamed.Value.Name.Should().Be("drink water");
        DomainTimer stored = db.Timers.Single();
        stored.Id.Should().Be(timer.Id);
        stored.Name.Should().Be("drink water");
    }

    [Fact]
    public async Task A_timer_rename_to_a_name_another_timer_holds_is_refused_and_nothing_changes()
    {
        CommandsTestDbContext db = CommandsTestDbContext.New();
        TimerManagementService sut = BuildTimers(db);
        await AddTimerAsync(sut, "hydrate");
        TimerDto second = await AddTimerAsync(sut, "stretch");

        Result<TimerDto> renamed = await sut.UpdateAsync(
            Channel.ToString(),
            second.Id,
            new UpdateTimerDto { Name = "hydrate" }
        );

        renamed.IsFailure.Should().BeTrue();
        renamed.ErrorCode.Should().Be("ALREADY_EXISTS");
        renamed.ErrorMessage.Should().Contain("hydrate");
        db.Timers.Single(t => t.Id == second.Id).Name.Should().Be("stretch");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_timer_rename_to_an_empty_name_is_refused(string name)
    {
        CommandsTestDbContext db = CommandsTestDbContext.New();
        TimerManagementService sut = BuildTimers(db);
        TimerDto timer = await AddTimerAsync(sut, "hydrate");

        Result<TimerDto> renamed = await sut.UpdateAsync(
            Channel.ToString(),
            timer.Id,
            new UpdateTimerDto { Name = name }
        );

        renamed.IsFailure.Should().BeTrue();
        renamed.ErrorCode.Should().Be("VALIDATION_FAILED");
        db.Timers.Single().Name.Should().Be("hydrate");
    }

    [Fact]
    public async Task A_timer_rename_to_a_name_over_100_characters_is_refused()
    {
        CommandsTestDbContext db = CommandsTestDbContext.New();
        TimerManagementService sut = BuildTimers(db);
        TimerDto timer = await AddTimerAsync(sut, "hydrate");

        Result<TimerDto> renamed = await sut.UpdateAsync(
            Channel.ToString(),
            timer.Id,
            new UpdateTimerDto { Name = new string('x', 101) }
        );

        renamed.IsFailure.Should().BeTrue();
        renamed.ErrorCode.Should().Be("VALIDATION_FAILED");
        db.Timers.Single().Name.Should().Be("hydrate");
    }

    [Fact]
    public async Task A_pipeline_rename_stores_the_trimmed_name_and_keeps_the_id()
    {
        CommandsTestDbContext db = CommandsTestDbContext.New();
        PipelineEntity pipeline = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = Channel,
            Name = "raid greeting",
        };
        db.Pipelines.Add(pipeline);
        await db.SaveChangesAsync();

        Result<PipelineDto> renamed = await BuildPipelines(db)
            .UpdateAsync(
                Channel.ToString(),
                pipeline.Id,
                new UpdatePipelineDto { Name = " welcome raiders " }
            );

        renamed.IsSuccess.Should().BeTrue();
        renamed.Value.Id.Should().Be(pipeline.Id);
        PipelineEntity stored = db.Pipelines.Single();
        stored.Id.Should().Be(pipeline.Id);
        stored.Name.Should().Be("welcome raiders");
    }

    [Fact]
    public async Task A_pipeline_rename_to_an_empty_name_is_refused_and_the_name_stays()
    {
        CommandsTestDbContext db = CommandsTestDbContext.New();
        PipelineEntity pipeline = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = Channel,
            Name = "raid greeting",
        };
        db.Pipelines.Add(pipeline);
        await db.SaveChangesAsync();

        Result<PipelineDto> renamed = await BuildPipelines(db)
            .UpdateAsync(Channel.ToString(), pipeline.Id, new UpdatePipelineDto { Name = "  " });

        renamed.IsFailure.Should().BeTrue();
        renamed.ErrorCode.Should().Be("VALIDATION_FAILED");
        db.Pipelines.Single().Name.Should().Be("raid greeting");
    }

    [Fact]
    public async Task A_script_rename_stores_the_trimmed_name_and_keeps_the_id()
    {
        CommandsTestDbContext db = CommandsTestDbContext.New();
        CodeScript script = new() { BroadcasterId = Channel, Name = "lucky" };
        db.CodeScripts.Add(script);
        await db.SaveChangesAsync();

        Result<CodeScriptDetailDto> renamed = await BuildScripts(db)
            .RenameAsync(script.Id, " lucky feather ");

        renamed.IsSuccess.Should().BeTrue();
        renamed.Value.Id.Should().Be(script.Id);
        renamed.Value.Name.Should().Be("lucky feather");
        CodeScript stored = db.CodeScripts.Single();
        stored.Id.Should().Be(script.Id);
        stored.Name.Should().Be("lucky feather");
    }

    [Fact]
    public async Task A_script_rename_to_a_name_another_script_holds_is_refused()
    {
        CommandsTestDbContext db = CommandsTestDbContext.New();
        CodeScript first = new() { BroadcasterId = Channel, Name = "lucky" };
        CodeScript second = new() { BroadcasterId = Channel, Name = "unlucky" };
        db.CodeScripts.AddRange(first, second);
        await db.SaveChangesAsync();

        Result<CodeScriptDetailDto> renamed = await BuildScripts(db)
            .RenameAsync(second.Id, "lucky");

        renamed.IsFailure.Should().BeTrue();
        renamed.ErrorCode.Should().Be("ALREADY_EXISTS");
        db.CodeScripts.Single(s => s.Id == second.Id).Name.Should().Be("unlucky");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_script_rename_to_an_empty_name_is_refused(string name)
    {
        CommandsTestDbContext db = CommandsTestDbContext.New();
        CodeScript script = new() { BroadcasterId = Channel, Name = "lucky" };
        db.CodeScripts.Add(script);
        await db.SaveChangesAsync();

        Result<CodeScriptDetailDto> renamed = await BuildScripts(db).RenameAsync(script.Id, name);

        renamed.IsFailure.Should().BeTrue();
        renamed.ErrorCode.Should().Be("VALIDATION_FAILED");
        db.CodeScripts.Single().Name.Should().Be("lucky");
    }

    [Fact]
    public async Task A_script_rename_to_a_name_over_100_characters_is_refused()
    {
        CommandsTestDbContext db = CommandsTestDbContext.New();
        CodeScript script = new() { BroadcasterId = Channel, Name = "lucky" };
        db.CodeScripts.Add(script);
        await db.SaveChangesAsync();

        Result<CodeScriptDetailDto> renamed = await BuildScripts(db)
            .RenameAsync(script.Id, new string('x', 101));

        renamed.IsFailure.Should().BeTrue();
        renamed.ErrorCode.Should().Be("VALIDATION_FAILED");
    }
}
