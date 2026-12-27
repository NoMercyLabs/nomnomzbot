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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Content.Commands;
using NomNomzBot.Infrastructure.Platform.Templating;
using NomNomzBot.Infrastructure.Tests.Content;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// The events that start with a supplied pipeline: a reset gives that pipeline back at once, and a restart
/// changes nothing after a reset or after the streamer switched the event off.
/// </summary>
public sealed class SuppliedEventFlowTests
{
    private static readonly Guid Tenant = Guid.Parse("019f4b00-7777-7000-8000-000000000001");

    private static async Task<SeedTestDbContext> NewChannelAsync()
    {
        SeedTestDbContext db = SeedTestDbContext.New();
        db.Channels.Add(
            new()
            {
                Id = Tenant,
                OwnerUserId = Tenant,
                Name = "supplied-flow-channel",
                NameNormalized = "supplied-flow-channel",
            }
        );
        await db.SaveChangesAsync();
        await new EventResponseDefaultsSeeder(db).SeedAsync(Tenant);
        await new RaidResponseFlowSeeder(db).SeedAsync(Tenant);
        await new CheerResponseFlowSeeder(db).SeedAsync(Tenant);
        await new RaidStartFlowSeeder(db).SeedNewChannelAsync(Tenant);
        await new RaidCommitFlowSeeder(db).SeedNewChannelAsync(Tenant);
        return db;
    }

    private static async Task RestartAsync(SeedTestDbContext db)
    {
        await new EventResponseDefaultsSeeder(db).SeedAsync();
        await new RaidCommitFlowSeeder(db).SeedAsync();
        await new RaidStartFlowSeeder(db).SeedAsync();
        await new RaidResponseFlowSeeder(db).SeedAsync();
        await new CheerResponseFlowSeeder(db).SeedAsync();
    }

    private static EventResponseService Service(SeedTestDbContext db) =>
        new(db, Substitute.For<IEventBus>(), new TemplateHelperValidator());

    private static Task<EventResponse> RowAsync(SeedTestDbContext db, string eventType) =>
        db.EventResponses.AsNoTracking().SingleAsync(row => row.EventType == eventType);

    [Theory]
    [InlineData("channel.cheer")]
    [InlineData("channel.raid")]
    [InlineData("channel.raid.start")]
    [InlineData("channel.raid.out")]
    public async Task A_reset_gives_the_supplied_pipeline_back_and_a_restart_adds_no_second_one(
        string eventType
    )
    {
        SeedTestDbContext db = await NewChannelAsync();
        Guid? supplied = (await RowAsync(db, eventType)).PipelineId;
        supplied.Should().NotBeNull();
        EventResponseService service = Service(db);
        await service.UpsertAsync(
            Tenant.ToString(),
            eventType,
            new()
            {
                ResponseType = "chat_message",
                Message = "My own line",
                PipelineId = Guid.Empty,
            }
        );

        Result reset = await service.ResetToDefaultAsync(
            Tenant.ToString(),
            eventType,
            confirmed: true
        );
        reset.IsSuccess.Should().BeTrue(reset.ErrorMessage);
        await RestartAsync(db);

        EventResponse row = await RowAsync(db, eventType);
        row.PipelineId.Should().Be(supplied);
        row.ResponseType.Should().Be("pipeline");
        row.Message.Should().BeNull();
        row.IsEnabled.Should().BeTrue();
        row.FollowsPlatformDefault.Should().BeFalse("the executor runs only a row of its own");
        (await db.Pipelines.CountAsync()).Should().Be(4, "each event has one supplied pipeline");
    }

    [Theory]
    [InlineData("channel.cheer")]
    [InlineData("channel.raid")]
    [InlineData("channel.raid.start")]
    [InlineData("channel.raid.out")]
    public async Task An_event_the_streamer_switched_off_stays_off_after_a_restart(string eventType)
    {
        SeedTestDbContext db = await NewChannelAsync();
        await Service(db).UpsertAsync(Tenant.ToString(), eventType, new() { IsEnabled = false });

        await RestartAsync(db);

        EventResponse row = await RowAsync(db, eventType);
        row.IsEnabled.Should().BeFalse();
        row.FollowsPlatformDefault.Should().BeFalse("a platform default could switch it on again");
    }
}
