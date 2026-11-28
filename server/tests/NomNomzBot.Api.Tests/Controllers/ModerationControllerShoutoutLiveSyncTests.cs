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
using Microsoft.AspNetCore.Mvc;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NSubstitute;
using NSubstitute.Core;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// Proves a saved or removed shoutout message (the channel template or a per-target override) tells every open
/// dashboard of that channel: one <see cref="ChannelConfigChangedEvent"/> in the <c>shoutouts</c> domain, scoped
/// to the channel, and none when nothing changed.
/// </summary>
public sealed class ModerationControllerShoutoutLiveSyncTests
{
    private static ModerationController Build(
        ApiTestDbContext db,
        IEventBus eventBus,
        Result? bindingAnswer = null
    )
    {
        ITemplateHelperValidator validator = Substitute.For<ITemplateHelperValidator>();
        validator
            .Validate(Arg.Any<string?>(), Arg.Any<TemplateHelperContext>())
            .Returns(Result.Success());

        return new(
            Substitute.For<IModerationService>(),
            Substitute.For<IOperatorNetworkBanService>(),
            Substitute.For<IViewerReportService>(),
            Substitute.For<IModerationQueueService>(),
            Substitute.For<ISharedBanService>(),
            Substitute.For<INetworkNukeService>(),
            Substitute.For<IModerationEscalationService>(),
            Substitute.For<ICurrentUserService>(),
            db,
            TimeProvider.System,
            Substitute.For<ITwitchModerationApi>(),
            validator,
            Substitute.For<IModerationHistoryService>(),
            Substitute.For<IMassBanConsentService>(),
            [],
            Substitute.For<IShoutoutSuggestionService>(),
            eventBus,
            Substitute.For<IOwnNameSpamRemovalService>(),
            TestBindingAccess.Returning(bindingAnswer ?? Result.Success())
        );
    }

    [Fact]
    public async Task A_binding_the_caller_may_not_run_is_refused_and_the_channel_stays_unchanged()
    {
        await using ApiTestDbContext db = ApiTestDbContext.New();
        Guid channelId = SeedChannel(db);
        IEventBus eventBus = Substitute.For<IEventBus>();
        ModerationController controller = Build(
            db,
            eventBus,
            Result.Failure("No permission.", "FORBIDDEN")
        );

        IActionResult result = await controller.SetShoutoutTemplate(
            channelId.ToString(),
            new("Go follow {{user}}", new(BindingTargetKind.Action, ActionType: "ban_user")),
            CancellationToken.None
        );

        result.Should().BeAssignableTo<ObjectResult>().Which.StatusCode.Should().Be(403);
        Channel stored = db.Channels.Single();
        stored.ShoutoutTemplate.Should().BeNull();
        stored.GetBindingTarget().Should().BeNull();
        eventBus.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task An_unchanged_binding_saves_for_a_caller_who_could_not_set_it()
    {
        await using ApiTestDbContext db = ApiTestDbContext.New();
        Guid channelId = SeedChannel(db);
        BindingTarget target = new(BindingTargetKind.Action, ActionType: "ban_user");
        await Build(db, Substitute.For<IEventBus>())
            .SetShoutoutTemplate(
                channelId.ToString(),
                new("first", target),
                CancellationToken.None
            );

        IActionResult result = await Build(
                db,
                Substitute.For<IEventBus>(),
                Result.Failure("No permission.", "FORBIDDEN")
            )
            .SetShoutoutTemplate(
                channelId.ToString(),
                new("second", target),
                CancellationToken.None
            );

        result.Should().BeOfType<NoContentResult>();
        Channel stored = db.Channels.Single();
        stored.ShoutoutTemplate.Should().Be("second");
        stored.GetBindingTarget()!.ActionType.Should().Be("ban_user");
    }

    private static Guid SeedChannel(ApiTestDbContext db)
    {
        Guid id = Guid.CreateVersion7();
        db.Channels.Add(
            new()
            {
                Id = id,
                Name = "streamer",
                NameNormalized = "streamer",
            }
        );
        db.SaveChanges();
        return id;
    }

    private static ChannelConfigChangedEvent Published(IEventBus eventBus)
    {
        IEnumerable<ICall> calls = eventBus.ReceivedCalls();
        return calls
            .Select(c => c.GetArguments()[0])
            .OfType<ChannelConfigChangedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
    }

    [Fact]
    public async Task Saving_the_channel_template_publishes_a_shoutouts_event_for_that_channel()
    {
        await using ApiTestDbContext db = ApiTestDbContext.New();
        Guid channelId = SeedChannel(db);
        IEventBus eventBus = Substitute.For<IEventBus>();
        ModerationController controller = Build(db, eventBus);

        IActionResult result = await controller.SetShoutoutTemplate(
            channelId.ToString(),
            new("Go follow {{user}}"),
            CancellationToken.None
        );

        result.Should().BeOfType<NoContentResult>();
        ChannelConfigChangedEvent published = Published(eventBus);
        published.BroadcasterId.Should().Be(channelId);
        published.Domain.Should().Be("shoutouts");
        published.Action.Should().Be("updated");
    }

    [Fact]
    public async Task Saving_an_override_publishes_created_then_updated_for_that_channel()
    {
        await using ApiTestDbContext db = ApiTestDbContext.New();
        Guid channelId = SeedChannel(db);
        IEventBus eventBus = Substitute.For<IEventBus>();
        ModerationController controller = Build(db, eventBus);

        await controller.SetShoutoutOverride(
            channelId.ToString(),
            new("1001", "Target", "first line"),
            CancellationToken.None
        );
        await controller.SetShoutoutOverride(
            channelId.ToString(),
            new("1001", "Target", "second line"),
            CancellationToken.None
        );

        List<ChannelConfigChangedEvent> events = eventBus
            .ReceivedCalls()
            .Select(c => c.GetArguments()[0])
            .OfType<ChannelConfigChangedEvent>()
            .ToList();
        events.Select(e => e.Action).Should().Equal("created", "updated");
        events
            .Should()
            .AllSatisfy(e =>
            {
                e.BroadcasterId.Should().Be(channelId);
                e.Domain.Should().Be("shoutouts");
                e.EntityId.Should().Be("1001");
            });
    }

    [Fact]
    public async Task Removing_an_override_publishes_deleted_and_a_missing_one_publishes_nothing()
    {
        await using ApiTestDbContext db = ApiTestDbContext.New();
        Guid channelId = SeedChannel(db);
        IEventBus eventBus = Substitute.For<IEventBus>();
        ModerationController controller = Build(db, eventBus);
        await controller.SetShoutoutOverride(
            channelId.ToString(),
            new("1001", "Target", "a line"),
            CancellationToken.None
        );
        eventBus.ClearReceivedCalls();

        await controller.DeleteShoutoutOverride(
            channelId.ToString(),
            "1001",
            CancellationToken.None
        );
        ChannelConfigChangedEvent published = Published(eventBus);
        published.BroadcasterId.Should().Be(channelId);
        published.Domain.Should().Be("shoutouts");
        published.Action.Should().Be("deleted");
        published.EntityId.Should().Be("1001");

        eventBus.ClearReceivedCalls();
        IActionResult missing = await controller.DeleteShoutoutOverride(
            channelId.ToString(),
            "1001",
            CancellationToken.None
        );

        missing.Should().BeOfType<NotFoundObjectResult>();
        eventBus.ReceivedCalls().Should().BeEmpty();
    }
}
