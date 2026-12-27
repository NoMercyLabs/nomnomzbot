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
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Platform.Templating;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// Proves <see cref="CommandService"/> publishes the E5 dashboard live-sync event after every successful
/// create/update/delete so a second open dashboard's Commands page refetches, and that a rejected mutation
/// (duplicate name, unknown command) never publishes.
/// </summary>
public sealed class CommandServiceTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-000000000e01");

    /// <summary>A fresh relational test database with the owning channel row seeded — every audit
    /// <c>Record</c> the service writes carries a real <c>BroadcasterId</c> foreign key, which the
    /// relational test database enforces.</summary>
    private static CommandsTestDbContext NewDb()
    {
        CommandsTestDbContext db = CommandsTestDbContext.New();
        db.Channels.Add(
            new()
            {
                Id = Channel,
                OwnerUserId = Channel,
                Name = "command-service-channel",
                NameNormalized = "command-service-channel",
            }
        );
        db.SaveChanges();
        return db;
    }

    private static (CommandService Sut, RecordingEventBus Bus) Build()
    {
        CommandsTestDbContext db = NewDb();
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        RecordingEventBus bus = new();
        return (
            new(
                db,
                registry,
                bus,
                Billing.TestQuota.Unlimited(),
                new TemplateHelperValidator(),
                new CommandBindingGuard([])
            ),
            bus
        );
    }

    private static CreateCommandDto Req(string name = "hello") =>
        new() { Name = name, TemplateResponse = "hi there" };

    [Fact]
    public async Task Speak_with_tts_round_trips_through_create_update_and_list()
    {
        (CommandService sut, RecordingEventBus _) = Build();

        CommandDto created = (
            await sut.CreateAsync(
                Channel.ToString(),
                new CreateCommandDto
                {
                    Name = "spoken",
                    TemplateResponse = "hello",
                    SpeakWithTts = true,
                }
            )
        ).Value;
        created.SpeakWithTts.Should().BeTrue();

        CommandDto updated = (
            await sut.UpdateAsync(
                Channel.ToString(),
                "spoken",
                new UpdateCommandDto { SpeakWithTts = false }
            )
        ).Value;
        updated.SpeakWithTts.Should().BeFalse();
        (await sut.GetAsync(Channel.ToString(), "spoken")).Value.SpeakWithTts.Should().BeFalse();
    }

    [Fact]
    public async Task A_regex_that_does_not_compile_is_stored_by_neither_create_nor_update()
    {
        (CommandService sut, _) = Build();
        await sut.CreateAsync(Channel.ToString(), Req());

        Result<CommandDto> created = await sut.CreateAsync(
            Channel.ToString(),
            new()
            {
                Name = "broken",
                TemplateResponse = "hi",
                MatchMode = "Regex",
                MatchPattern = "(",
            }
        );
        Result<CommandDto> updated = await sut.UpdateAsync(
            Channel.ToString(),
            "hello",
            new() { MatchMode = "Regex", MatchPattern = "(" }
        );

        created.ErrorCode.Should().Be("VALIDATION_FAILED");
        updated.ErrorCode.Should().Be("VALIDATION_FAILED");
        (await sut.GetAsync(Channel.ToString(), "broken")).IsSuccess.Should().BeFalse();
        (await sut.GetAsync(Channel.ToString(), "hello")).Value.MatchPattern.Should().BeNull();
    }

    [Fact]
    public async Task Create_publishes_ChannelConfigChangedEvent_for_the_commands_domain()
    {
        (CommandService sut, RecordingEventBus bus) = Build();

        CommandDto created = (await sut.CreateAsync(Channel.ToString(), Req())).Value;

        bus.Published.OfType<ChannelConfigChangedEvent>()
            .Should()
            .ContainSingle(e =>
                e.BroadcasterId == Channel
                && e.Domain == "commands"
                && e.EntityId == created.Id.ToString()
                && e.Action == "created"
            );
    }

    [Fact]
    public async Task Create_of_a_duplicate_name_publishes_nothing()
    {
        (CommandService sut, RecordingEventBus bus) = Build();
        await sut.CreateAsync(Channel.ToString(), Req());
        bus.Published.Clear();

        Result<CommandDto> result = await sut.CreateAsync(Channel.ToString(), Req());

        result.IsSuccess.Should().BeFalse();
        bus.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task Update_publishes_an_updated_action()
    {
        (CommandService sut, RecordingEventBus bus) = Build();
        CommandDto created = (await sut.CreateAsync(Channel.ToString(), Req())).Value;
        bus.Published.Clear();

        await sut.UpdateAsync(Channel.ToString(), created.Name, new() { CooldownSeconds = 30 });

        bus.Published.OfType<ChannelConfigChangedEvent>()
            .Should()
            .ContainSingle(e =>
                e.Domain == "commands"
                && e.EntityId == created.Id.ToString()
                && e.Action == "updated"
            );
    }

    [Fact]
    public async Task Update_of_an_unknown_command_publishes_nothing()
    {
        (CommandService sut, RecordingEventBus bus) = Build();

        Result<CommandDto> result = await sut.UpdateAsync(Channel.ToString(), "missing", new());

        result.IsSuccess.Should().BeFalse();
        bus.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_publishes_a_deleted_action()
    {
        (CommandService sut, RecordingEventBus bus) = Build();
        CommandDto created = (await sut.CreateAsync(Channel.ToString(), Req())).Value;
        bus.Published.Clear();

        (await sut.DeleteAsync(Channel.ToString(), created.Name)).IsSuccess.Should().BeTrue();

        bus.Published.OfType<ChannelConfigChangedEvent>()
            .Should()
            .ContainSingle(e =>
                e.Domain == "commands"
                && e.EntityId == created.Id.ToString()
                && e.Action == "deleted"
            );
    }

    [Fact]
    public async Task Delete_of_an_unknown_command_publishes_nothing()
    {
        (CommandService sut, RecordingEventBus bus) = Build();

        Result result = await sut.DeleteAsync(Channel.ToString(), "missing");

        result.IsSuccess.Should().BeFalse();
        bus.Published.Should().BeEmpty();
    }

    // ─── S013: deleting a command leaves an audit trail naming the actor ──────

    [Fact]
    public async Task Delete_WithAnActor_RecordsAnAuditRowNamingThemBeforeRemovingTheCommand()
    {
        CommandsTestDbContext db = NewDb();
        CommandService sut = new(
            db,
            Substitute.For<IChannelRegistry>(),
            new RecordingEventBus(),
            Billing.TestQuota.Unlimited(),
            new TemplateHelperValidator(),
            new CommandBindingGuard([])
        );
        CommandDto created = (await sut.CreateAsync(Channel.ToString(), Req())).Value;
        string actorId = Guid.Parse("0192a000-0000-7000-8000-0000000000ea").ToString();

        Result result = await sut.DeleteAsync(Channel.ToString(), created.Name, actorId);

        result.IsSuccess.Should().BeTrue();
        List<NomNomzBot.Domain.Platform.Entities.Record> rows = await db
            .Records.Where(r => r.RecordType == "command_action")
            .ToListAsync();
        rows.Should().ContainSingle();
        NomNomzBot.Domain.Platform.Entities.Record row = rows.Single();
        row.BroadcasterId.Should().Be(Channel);
        row.UserId.Should().Be(actorId);
        row.Data.Should().Contain(created.Name);
    }

    [Fact]
    public async Task Delete_WithNoActorSupplied_StillRecordsAnAuditRow()
    {
        CommandsTestDbContext db = NewDb();
        CommandService sut = new(
            db,
            Substitute.For<IChannelRegistry>(),
            new RecordingEventBus(),
            Billing.TestQuota.Unlimited(),
            new TemplateHelperValidator(),
            new CommandBindingGuard([])
        );
        CommandDto created = (await sut.CreateAsync(Channel.ToString(), Req())).Value;

        await sut.DeleteAsync(Channel.ToString(), created.Name);

        // No actor was supplied — the row still exists (never silently skipped), attributed to the channel
        // itself so an unattributed deletion is at least visible in the trail, never invisible.
        NomNomzBot.Domain.Platform.Entities.Record row = await db.Records.SingleAsync(r =>
            r.RecordType == "command_action"
        );
        row.UserId.Should().Be(Channel.ToString());
    }

    [Fact]
    public async Task Create_persists_prefix_match_and_per_user_cooldown_fields()
    {
        (CommandService sut, _) = Build();

        CreateCommandDto request = new()
        {
            Name = "greet",
            TemplateResponse = "hi there",
            PrefixMode = "Custom",
            CustomPrefix = "?",
            MatchMode = "Regex",
            MatchPattern = "^gr[ae]et$",
            CooldownSeconds = 60,
            UserCooldownSeconds = 15,
            MinPermissionLevel = "Moderator",
            IsEnabled = false,
        };

        CommandDto created = (await sut.CreateAsync(Channel.ToString(), request)).Value;

        // The returned shape carries the newly-exposed fields verbatim…
        created.PrefixMode.Should().Be("Custom");
        created.CustomPrefix.Should().Be("?");
        created.MatchMode.Should().Be("Regex");
        created.MatchPattern.Should().Be("^gr[ae]et$");
        created.UserCooldownSeconds.Should().Be(15);
        created.MinPermissionLevel.Should().Be("Moderator");
        created.IsEnabled.Should().BeFalse();

        // …and they are actually persisted (a re-fetch reads them back, not just the create echo).
        CommandDto fetched = (await sut.GetAsync(Channel.ToString(), "greet")).Value;
        fetched.PrefixMode.Should().Be("Custom");
        fetched.CustomPrefix.Should().Be("?");
        fetched.MatchMode.Should().Be("Regex");
        fetched.MatchPattern.Should().Be("^gr[ae]et$");
        fetched.UserCooldownSeconds.Should().Be(15);
        fetched.IsEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task Update_patches_prefix_match_and_per_user_cooldown_fields()
    {
        (CommandService sut, _) = Build();
        await sut.CreateAsync(Channel.ToString(), Req("greet"));

        await sut.UpdateAsync(
            Channel.ToString(),
            "greet",
            new()
            {
                PrefixMode = "None",
                MatchMode = "Regex",
                MatchPattern = "^hey$",
                UserCooldownSeconds = 42,
            }
        );

        CommandDto fetched = (await sut.GetAsync(Channel.ToString(), "greet")).Value;
        fetched.PrefixMode.Should().Be("None");
        fetched.MatchMode.Should().Be("Regex");
        fetched.MatchPattern.Should().Be("^hey$");
        fetched.UserCooldownSeconds.Should().Be(42);
    }

    [Fact]
    public async Task Update_with_empty_custom_prefix_clears_it()
    {
        (CommandService sut, _) = Build();
        await sut.CreateAsync(
            Channel.ToString(),
            new()
            {
                Name = "greet",
                TemplateResponse = "hi there",
                PrefixMode = "Custom",
                CustomPrefix = "?",
            }
        );

        await sut.UpdateAsync(
            Channel.ToString(),
            "greet",
            new() { PrefixMode = "Default", CustomPrefix = "" }
        );

        CommandDto fetched = (await sut.GetAsync(Channel.ToString(), "greet")).Value;
        fetched.PrefixMode.Should().Be("Default");
        fetched.CustomPrefix.Should().BeNull();
    }

    // ─── S042: save-time template helper validation ───────────────────────────

    [Fact]
    public async Task Create_WithAnUnknownTemplateHelper_IsRejectedNamingTheKeyAndPersistsNothing()
    {
        (CommandService sut, RecordingEventBus bus) = Build();

        Result<CommandDto> result = await sut.CreateAsync(
            Channel.ToString(),
            new() { Name = "broken", TemplateResponse = "Hi {user.nmae}!" }
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        result.ErrorMessage.Should().Contain("user.nmae");
        bus.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_WithAllValidTemplateHelpers_Succeeds()
    {
        (CommandService sut, _) = Build();

        Result<CommandDto> result = await sut.CreateAsync(
            Channel.ToString(),
            new() { Name = "greetvalid", TemplateResponse = "Hi {user.name}, arg was {args.1}!" }
        );

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Update_WithAnUnknownTemplateHelperInAVariation_IsRejectedAndLeavesTheCommandUnchanged()
    {
        (CommandService sut, RecordingEventBus bus) = Build();
        await sut.CreateAsync(Channel.ToString(), Req("varfix"));
        bus.Published.Clear();

        Result<CommandDto> result = await sut.UpdateAsync(
            Channel.ToString(),
            "varfix",
            new() { TemplateResponses = ["still fine", "Hi {totally.bogus.helper}"] }
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Contain("totally.bogus.helper");
        bus.Published.Should().BeEmpty();

        CommandDto unchanged = (await sut.GetAsync(Channel.ToString(), "varfix")).Value;
        unchanged.TemplateResponse.Should().Be("hi there");
    }

    [Fact]
    public async Task Update_WithAName_RenamesTheCommandAndItIsFindableUnderTheNewName()
    {
        (CommandService sut, RecordingEventBus bus) = Build();
        CommandDto created = (await sut.CreateAsync(Channel.ToString(), Req("oldname"))).Value;
        bus.Published.Clear();

        Result<CommandDto> result = await sut.UpdateAsync(
            Channel.ToString(),
            "oldname",
            new() { Name = "newname" }
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Name.Should().Be("newname");

        // The old trigger no longer resolves the command...
        Result<CommandDto> oldLookup = await sut.GetAsync(Channel.ToString(), "oldname");
        oldLookup.IsSuccess.Should().BeFalse();

        // ...and the new trigger does, with the same identity and its other fields untouched.
        CommandDto renamed = (await sut.GetAsync(Channel.ToString(), "newname")).Value;
        renamed.Id.Should().Be(created.Id);
        renamed.TemplateResponse.Should().Be("hi there");

        bus.Published.OfType<ChannelConfigChangedEvent>()
            .Should()
            .ContainSingle(e => e.EntityId == created.Id.ToString() && e.Action == "updated");
    }

    // ─── Pipeline ownership: a request must not bind a pipeline id from another channel ──

    [Fact]
    public async Task Create_refuses_a_pipeline_id_from_another_channel_and_persists_nothing()
    {
        CommandsTestDbContext db = NewDb();
        RecordingEventBus bus = new();
        CommandService sut = new(
            db,
            Substitute.For<IChannelRegistry>(),
            bus,
            Billing.TestQuota.Unlimited(),
            new TemplateHelperValidator(),
            new CommandBindingGuard([])
        );
        Guid otherChannel = Guid.NewGuid();
        Guid foreignPipelineId = Guid.NewGuid();
        db.Pipelines.Add(
            new()
            {
                Id = foreignPipelineId,
                BroadcasterId = otherChannel,
                Name = "someone else's pipeline",
                TriggerKind = "command",
            }
        );
        await db.SaveChangesAsync();

        Result<CommandDto> result = await sut.CreateAsync(
            Channel.ToString(),
            new()
            {
                Name = "steal",
                TemplateResponse = "hi",
                PipelineId = foreignPipelineId,
            }
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("PIPELINE_NOT_IN_CHANNEL");
        bus.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task Update_refuses_a_pipeline_id_from_another_channel_and_leaves_the_command_unchanged()
    {
        CommandsTestDbContext db = NewDb();
        RecordingEventBus bus = new();
        CommandService sut = new(
            db,
            Substitute.For<IChannelRegistry>(),
            bus,
            Billing.TestQuota.Unlimited(),
            new TemplateHelperValidator(),
            new CommandBindingGuard([])
        );
        CommandDto created = (await sut.CreateAsync(Channel.ToString(), Req("pipefix"))).Value;
        bus.Published.Clear();
        Guid otherChannel = Guid.NewGuid();
        Guid foreignPipelineId = Guid.NewGuid();
        db.Pipelines.Add(
            new()
            {
                Id = foreignPipelineId,
                BroadcasterId = otherChannel,
                Name = "someone else's pipeline",
                TriggerKind = "command",
            }
        );
        await db.SaveChangesAsync();

        Result<CommandDto> result = await sut.UpdateAsync(
            Channel.ToString(),
            "pipefix",
            new() { PipelineId = foreignPipelineId }
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("PIPELINE_NOT_IN_CHANNEL");
        bus.Published.Should().BeEmpty();
        CommandDto unchanged = (await sut.GetAsync(Channel.ToString(), "pipefix")).Value;
        unchanged.Id.Should().Be(created.Id);
        unchanged.PipelineId.Should().BeNull();
    }

    [Fact]
    public async Task Update_RenamingToAnExistingCommandsName_FailsAndLeavesBothCommandsUnchanged()
    {
        (CommandService sut, RecordingEventBus bus) = Build();
        await sut.CreateAsync(Channel.ToString(), Req("first"));
        await sut.CreateAsync(Channel.ToString(), Req("second"));
        bus.Published.Clear();

        Result<CommandDto> result = await sut.UpdateAsync(
            Channel.ToString(),
            "first",
            new() { Name = "second" }
        );

        result.IsFailure.Should().BeTrue();
        bus.Published.Should().BeEmpty();

        (await sut.GetAsync(Channel.ToString(), "first")).IsSuccess.Should().BeTrue();
        (await sut.GetAsync(Channel.ToString(), "second")).IsSuccess.Should().BeTrue();
    }

    private static BindingTarget SoundTarget() =>
        new(
            BindingTargetKind.Action,
            ActionType: "play_sound",
            Params: new Dictionary<string, JsonElement>
            {
                ["name"] = JsonSerializer.SerializeToElement("airhorn"),
                ["volume"] = JsonSerializer.SerializeToElement(40),
            }
        );

    private static void ShouldBeTheSoundTarget(BindingTarget? target)
    {
        target.Should().NotBeNull();
        target.Kind.Should().Be(BindingTargetKind.Action);
        target.ActionType.Should().Be("play_sound");
        target.Id.Should().BeNull();
        target.Params!["name"].GetString().Should().Be("airhorn");
        target.Params["volume"].GetInt32().Should().Be(40);
    }

    [Fact]
    public async Task Create_with_an_action_target_persists_it_and_returns_it_on_every_read()
    {
        (CommandService sut, RecordingEventBus _) = Build();

        CommandDto created = (
            await sut.CreateAsync(
                Channel.ToString(),
                new CreateCommandDto
                {
                    Name = "airhorn",
                    Tier = "pipeline",
                    Target = SoundTarget(),
                }
            )
        ).Value;

        ShouldBeTheSoundTarget(created.Target);
        created.PipelineId.Should().BeNull();
        ShouldBeTheSoundTarget((await sut.GetAsync(Channel.ToString(), "airhorn")).Value.Target);
        CommandListItem listed = (
            await sut.ListAsync(Channel.ToString(), new PaginationParams())
        ).Value.Items.Single();
        ShouldBeTheSoundTarget(listed.Target);
    }

    [Fact]
    public async Task Create_with_a_command_target_persists_the_target_command_id()
    {
        (CommandService sut, RecordingEventBus _) = Build();
        CommandDto hug = (await sut.CreateAsync(Channel.ToString(), Req("hug"))).Value;

        CommandDto created = (
            await sut.CreateAsync(
                Channel.ToString(),
                new CreateCommandDto
                {
                    Name = "cuddle",
                    Tier = "pipeline",
                    Target = new BindingTarget(BindingTargetKind.Command, hug.Id.ToString()),
                }
            )
        ).Value;

        created.Target.Should().NotBeNull();
        created.Target!.Kind.Should().Be(BindingTargetKind.Command);
        created.Target.Id.Should().Be(hug.Id.ToString());
        created.Target.ActionType.Should().BeNull();
        BindingTarget? read = (await sut.GetAsync(Channel.ToString(), "cuddle")).Value.Target;
        read!.Kind.Should().Be(BindingTargetKind.Command);
        read.Id.Should().Be(hug.Id.ToString());
    }

    [Fact]
    public async Task Update_swaps_the_target_kind_and_leaves_no_trace_of_the_old_one()
    {
        (CommandService sut, RecordingEventBus _) = Build();
        CommandDto hug = (await sut.CreateAsync(Channel.ToString(), Req("hug"))).Value;
        await sut.CreateAsync(
            Channel.ToString(),
            new CreateCommandDto { Name = "bound", Tier = "pipeline" }
        );

        CommandDto toCommand = (
            await sut.UpdateAsync(
                Channel.ToString(),
                "bound",
                new UpdateCommandDto
                {
                    Target = new BindingTarget(BindingTargetKind.Command, hug.Id.ToString()),
                }
            )
        ).Value;
        toCommand.Target!.Kind.Should().Be(BindingTargetKind.Command);
        toCommand.Target.Id.Should().Be(hug.Id.ToString());

        CommandDto toAction = (
            await sut.UpdateAsync(
                Channel.ToString(),
                "bound",
                new UpdateCommandDto { Target = SoundTarget() }
            )
        ).Value;
        ShouldBeTheSoundTarget(toAction.Target);
        ShouldBeTheSoundTarget((await sut.GetAsync(Channel.ToString(), "bound")).Value.Target);

        CommandDto untouched = (
            await sut.UpdateAsync(
                Channel.ToString(),
                "bound",
                new UpdateCommandDto { Description = "renamed nothing" }
            )
        ).Value;
        ShouldBeTheSoundTarget(untouched.Target);
    }

    [Fact]
    public async Task Update_that_targets_the_command_itself_is_refused_and_keeps_the_old_binding()
    {
        (CommandService sut, RecordingEventBus bus) = Build();
        CommandDto self = (
            await sut.CreateAsync(
                Channel.ToString(),
                new CreateCommandDto
                {
                    Name = "loop",
                    Tier = "pipeline",
                    Target = SoundTarget(),
                }
            )
        ).Value;
        bus.Published.Clear();

        Result<CommandDto> result = await sut.UpdateAsync(
            Channel.ToString(),
            "loop",
            new UpdateCommandDto
            {
                Target = new BindingTarget(BindingTargetKind.Command, self.Id.ToString()),
            }
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        bus.Published.Should().BeEmpty();
        ShouldBeTheSoundTarget((await sut.GetAsync(Channel.ToString(), "loop")).Value.Target);
    }

    [Fact]
    public async Task Create_with_a_target_command_that_does_not_exist_is_refused()
    {
        (CommandService sut, RecordingEventBus _) = Build();

        Result<CommandDto> result = await sut.CreateAsync(
            Channel.ToString(),
            new CreateCommandDto
            {
                Name = "ghost",
                Tier = "pipeline",
                Target = new BindingTarget(BindingTargetKind.Command, Guid.NewGuid().ToString()),
            }
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        (await sut.GetAsync(Channel.ToString(), "ghost")).IsFailure.Should().BeTrue();
    }

    [Fact]
    public async Task Deleting_a_command_another_command_runs_is_refused_and_lists_that_command()
    {
        CommandsTestDbContext db = NewDb();
        CommandService sut = new(
            db,
            Substitute.For<IChannelRegistry>(),
            new RecordingEventBus(),
            Billing.TestQuota.Unlimited(),
            new TemplateHelperValidator(),
            new CommandBindingGuard([new CommandChainBindingUsageSource(db)])
        );
        CommandDto hug = (await sut.CreateAsync(Channel.ToString(), Req("hug"))).Value;
        await sut.CreateAsync(Channel.ToString(), Req("unrelated"));
        CommandDto cuddle = (
            await sut.CreateAsync(
                Channel.ToString(),
                new CreateCommandDto
                {
                    Name = "cuddle",
                    Tier = "pipeline",
                    Target = new BindingTarget(BindingTargetKind.Command, hug.Id.ToString()),
                }
            )
        ).Value;

        Result result = await sut.DeleteAsync(Channel.ToString(), "hug", "actor");

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("COMMAND_IN_USE");
        result
            .ErrorData.Should()
            .BeOfType<CommandInUse>()
            .Which.Usages.Should()
            .Equal(new BindingUsage("commands", cuddle.Id.ToString(), "cuddle"));
        (await sut.GetAsync(Channel.ToString(), "hug")).IsSuccess.Should().BeTrue();
    }
}
