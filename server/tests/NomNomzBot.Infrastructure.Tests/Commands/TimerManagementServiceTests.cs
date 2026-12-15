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
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Platform.Templating;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// Proves <see cref="TimerManagementService"/> publishes the E5 dashboard live-sync event after every successful
/// create/update/delete/toggle so a second open dashboard's Timers page refetches, and that a rejected mutation
/// (duplicate name, unknown timer) never publishes.
/// </summary>
public sealed class TimerManagementServiceTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-000000000f01");

    private static (TimerManagementService Sut, RecordingEventBus Bus) Build()
    {
        (TimerManagementService sut, RecordingEventBus bus, CommandsTestDbContext _) =
            BuildWithDb();
        return (sut, bus);
    }

    private static (
        TimerManagementService Sut,
        RecordingEventBus Bus,
        CommandsTestDbContext Db
    ) BuildWithDb()
    {
        CommandsTestDbContext db = CommandsTestDbContext.New();
        RecordingEventBus bus = new();
        return (
            new(db, bus, Billing.TestQuota.Unlimited(), new TemplateHelperValidator()),
            bus,
            db
        );
    }

    private static CreateTimerDto Req(string name = "greeting") =>
        new() { Name = name, Messages = ["hi"] };

    [Fact]
    public async Task Speak_with_tts_round_trips_and_existing_timers_stay_silent()
    {
        (TimerManagementService sut, RecordingEventBus _, CommandsTestDbContext db) = BuildWithDb();
        TimerDto existing = (await sut.CreateAsync(Channel.ToString(), Req())).Value;
        existing.SpeakWithTts.Should().BeFalse();
        db.Timers.Single().SpeakWithTts.Should().BeFalse();

        TimerDto spoken = (
            await sut.CreateAsync(
                Channel.ToString(),
                new CreateTimerDto
                {
                    Name = "spoken",
                    Messages = ["hello"],
                    SpeakWithTts = true,
                }
            )
        ).Value;
        spoken.SpeakWithTts.Should().BeTrue();

        TimerDto updated = (
            await sut.UpdateAsync(
                Channel.ToString(),
                spoken.Id,
                new UpdateTimerDto { SpeakWithTts = false }
            )
        ).Value;
        updated.SpeakWithTts.Should().BeFalse();
        (await sut.GetAsync(Channel.ToString(), spoken.Id)).Value.SpeakWithTts.Should().BeFalse();
    }

    [Fact]
    public async Task An_overlay_line_duration_outside_the_allowed_range_is_refused_on_create_and_update()
    {
        (TimerManagementService sut, RecordingEventBus bus, CommandsTestDbContext db) =
            BuildWithDb();
        ReplyLook look = new(ReplyHighlight.Primary, DurationSeconds: 30);
        TimerDto good = (
            await sut.CreateAsync(
                Channel.ToString(),
                new CreateTimerDto
                {
                    Name = "train",
                    Messages = ["choo"],
                    ReplyDelivery = new(ReplyTarget.Overlay, Look: look),
                }
            )
        ).Value;
        ReplyDelivery bad = new(ReplyTarget.Overlay, Look: new ReplyLook(DurationSeconds: -5));
        bus.Published.Clear();

        Result<TimerDto> created = await sut.CreateAsync(
            Channel.ToString(),
            new CreateTimerDto
            {
                Name = "other",
                Messages = ["x"],
                ReplyDelivery = bad,
            }
        );
        Result<TimerDto> updated = await sut.UpdateAsync(
            Channel.ToString(),
            good.Id,
            new UpdateTimerDto { ReplyDelivery = bad }
        );

        created.IsFailure.Should().BeTrue();
        created.ErrorCode.Should().Be("VALIDATION_FAILED");
        updated.IsFailure.Should().BeTrue();
        updated.ErrorCode.Should().Be("VALIDATION_FAILED");
        db.Timers.Should().ContainSingle();
        // The test database does not map the column, so the tracked row is what shows an untouched look.
        db.Timers.Single()
            .ReplyDelivery.Should()
            .Be(new ReplyDelivery(ReplyTarget.Overlay, Look: look));
        bus.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_publishes_ChannelConfigChangedEvent_for_the_timers_domain()
    {
        (TimerManagementService sut, RecordingEventBus bus) = Build();

        TimerDto created = (await sut.CreateAsync(Channel.ToString(), Req())).Value;

        bus.Published.OfType<ChannelConfigChangedEvent>()
            .Should()
            .ContainSingle(e =>
                e.BroadcasterId == Channel
                && e.Domain == "timers"
                && e.EntityId == created.Id.ToString()
                && e.Action == "created"
            );
    }

    [Fact]
    public async Task Create_of_a_duplicate_name_publishes_nothing()
    {
        (TimerManagementService sut, RecordingEventBus bus) = Build();
        await sut.CreateAsync(Channel.ToString(), Req());
        bus.Published.Clear();

        Result<TimerDto> result = await sut.CreateAsync(Channel.ToString(), Req());

        result.IsSuccess.Should().BeFalse();
        bus.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task Update_publishes_an_updated_action()
    {
        (TimerManagementService sut, RecordingEventBus bus) = Build();
        TimerDto created = (await sut.CreateAsync(Channel.ToString(), Req())).Value;
        bus.Published.Clear();

        await sut.UpdateAsync(Channel.ToString(), created.Id, new() { IntervalMinutes = 45 });

        bus.Published.OfType<ChannelConfigChangedEvent>()
            .Should()
            .ContainSingle(e =>
                e.Domain == "timers" && e.EntityId == created.Id.ToString() && e.Action == "updated"
            );
    }

    [Fact]
    public async Task FireOnce_round_trips_through_create_get_and_update()
    {
        (TimerManagementService sut, RecordingEventBus _) = Build();

        // Created as a one-shot: the flag persists and is reflected back.
        TimerDto created = (
            await sut.CreateAsync(
                Channel.ToString(),
                new()
                {
                    Name = "welcome-once",
                    Messages = ["hi"],
                    FireOnce = true,
                }
            )
        ).Value;
        created.FireOnce.Should().BeTrue();

        TimerDto fetched = (await sut.GetAsync(Channel.ToString(), created.Id)).Value;
        fetched.FireOnce.Should().BeTrue("the persisted timer is a one-shot");

        // Flipped back to a loop via update; other fields (name) untouched.
        TimerDto updated = (
            await sut.UpdateAsync(Channel.ToString(), created.Id, new() { FireOnce = false })
        ).Value;
        updated.FireOnce.Should().BeFalse("update cleared one-shot mode");
        updated.Name.Should().Be("welcome-once", "an unset field is left as-is");
    }

    [Fact]
    public async Task Categories_round_trip_through_create_get_and_update_and_an_absent_list_keeps_them()
    {
        (TimerManagementService sut, RecordingEventBus _) = Build();
        TimerCategory warships = new("twitch", "32502", "World of Warships");
        TimerCategory eve = new("youtube", "eve", "EVE Online");

        TimerDto plain = (await sut.CreateAsync(Channel.ToString(), Req("plain"))).Value;
        plain.Categories.Should().BeEmpty("a new timer starts with no category limit");

        TimerDto created = (
            await sut.CreateAsync(
                Channel.ToString(),
                new()
                {
                    Name = "fleet",
                    Messages = ["join"],
                    Categories = [warships],
                }
            )
        ).Value;
        created.Categories.Should().Equal(warships);
        (await sut.GetAsync(Channel.ToString(), created.Id))
            .Value.Categories.Should()
            .Equal(warships);

        TimerDto renamed = (
            await sut.UpdateAsync(Channel.ToString(), created.Id, new() { Name = "fleet-2" })
        ).Value;
        // An absent list leaves the limit as it was.
        renamed.Categories.Should().Equal(warships);

        TimerDto changed = (
            await sut.UpdateAsync(
                Channel.ToString(),
                created.Id,
                new() { Categories = [warships, eve] }
            )
        ).Value;
        changed.Categories.Should().Equal(warships, eve);

        TimerDto cleared = (
            await sut.UpdateAsync(Channel.ToString(), created.Id, new() { Categories = [] })
        ).Value;
        cleared.Categories.Should().BeEmpty("an empty list lifts the limit");
    }

    [Fact]
    public async Task Update_of_an_unknown_timer_publishes_nothing()
    {
        (TimerManagementService sut, RecordingEventBus bus) = Build();

        Result<TimerDto> result = await sut.UpdateAsync(
            Channel.ToString(),
            Guid.CreateVersion7(),
            new()
        );

        result.IsSuccess.Should().BeFalse();
        bus.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task Toggle_publishes_a_toggled_action()
    {
        (TimerManagementService sut, RecordingEventBus bus) = Build();
        TimerDto created = (await sut.CreateAsync(Channel.ToString(), Req())).Value;
        bus.Published.Clear();

        await sut.ToggleAsync(Channel.ToString(), created.Id);

        bus.Published.OfType<ChannelConfigChangedEvent>()
            .Should()
            .ContainSingle(e =>
                e.Domain == "timers" && e.EntityId == created.Id.ToString() && e.Action == "toggled"
            );
    }

    [Fact]
    public async Task Delete_publishes_a_deleted_action()
    {
        (TimerManagementService sut, RecordingEventBus bus) = Build();
        TimerDto created = (await sut.CreateAsync(Channel.ToString(), Req())).Value;
        bus.Published.Clear();

        (await sut.DeleteAsync(Channel.ToString(), created.Id)).IsSuccess.Should().BeTrue();

        bus.Published.OfType<ChannelConfigChangedEvent>()
            .Should()
            .ContainSingle(e =>
                e.Domain == "timers" && e.EntityId == created.Id.ToString() && e.Action == "deleted"
            );
    }

    [Fact]
    public async Task Delete_of_an_unknown_timer_publishes_nothing()
    {
        (TimerManagementService sut, RecordingEventBus bus) = Build();

        Result result = await sut.DeleteAsync(Channel.ToString(), Guid.CreateVersion7());

        result.IsSuccess.Should().BeFalse();
        bus.Published.Should().BeEmpty();
    }

    // ─── Pipeline ownership: a request must not bind a pipeline id from another channel ──

    [Fact]
    public async Task Create_refuses_a_pipeline_id_from_another_channel_and_persists_nothing()
    {
        (TimerManagementService sut, RecordingEventBus bus, CommandsTestDbContext db) =
            BuildWithDb();
        Guid otherChannel = Guid.NewGuid();
        Guid foreignPipelineId = Guid.NewGuid();
        db.Pipelines.Add(
            new()
            {
                Id = foreignPipelineId,
                BroadcasterId = otherChannel,
                Name = "someone else's pipeline",
                TriggerKind = "timer",
            }
        );
        await db.SaveChangesAsync();

        Result<TimerDto> result = await sut.CreateAsync(
            Channel.ToString(),
            new()
            {
                Name = "steal",
                Messages = ["hi"],
                PipelineId = foreignPipelineId,
            }
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("PIPELINE_NOT_IN_CHANNEL");
        bus.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task Update_refuses_a_pipeline_id_from_another_channel_and_leaves_the_timer_unchanged()
    {
        (TimerManagementService sut, RecordingEventBus bus, CommandsTestDbContext db) =
            BuildWithDb();
        TimerDto created = (await sut.CreateAsync(Channel.ToString(), Req())).Value;
        bus.Published.Clear();
        Guid otherChannel = Guid.NewGuid();
        Guid foreignPipelineId = Guid.NewGuid();
        db.Pipelines.Add(
            new()
            {
                Id = foreignPipelineId,
                BroadcasterId = otherChannel,
                Name = "someone else's pipeline",
                TriggerKind = "timer",
            }
        );
        await db.SaveChangesAsync();

        Result<TimerDto> result = await sut.UpdateAsync(
            Channel.ToString(),
            created.Id,
            new() { PipelineId = foreignPipelineId }
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("PIPELINE_NOT_IN_CHANNEL");
        bus.Published.Should().BeEmpty();
        TimerDto unchanged = (await sut.GetAsync(Channel.ToString(), created.Id)).Value;
        unchanged.PipelineId.Should().BeNull();
    }
}
