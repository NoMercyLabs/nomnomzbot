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
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// Proves the mass ban switch belongs to one channel: it is off for a new channel, a change touches only the named
/// channel, and switching off also declines what still waits for that channel and for no other.
/// </summary>
public sealed class ModerationControllerMassBanOptInTests
{
    private readonly IMassBanConsentService _massBan = Substitute.For<IMassBanConsentService>();
    private readonly IEventBus _eventBus = Substitute.For<IEventBus>();

    private ModerationController Build(ApiTestDbContext db) =>
        new(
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
            Substitute.For<ITemplateHelperValidator>(),
            Substitute.For<IModerationHistoryService>(),
            _massBan,
            [],
            Substitute.For<IShoutoutSuggestionService>(),
            _eventBus,
            Substitute.For<IOwnNameSpamRemovalService>()
        );

    private static Guid SeedChannel(ApiTestDbContext db, string name)
    {
        Guid id = Guid.CreateVersion7();
        db.Channels.Add(
            new()
            {
                Id = id,
                Name = name,
                NameNormalized = name,
            }
        );
        db.SaveChanges();
        return id;
    }

    private static async Task<List<string>> SwitchedOnAsync(ApiTestDbContext db)
    {
        db.ChangeTracker.Clear();
        return await db
            .Channels.AsNoTracking()
            .Where(channel => channel.AcceptsModeratorMassBans)
            .OrderBy(channel => channel.Name)
            .Select(channel => channel.Name)
            .ToListAsync();
    }

    [Fact]
    public async Task Switching_one_channel_on_or_off_leaves_every_other_channel_unchanged()
    {
        await using ApiTestDbContext db = ApiTestDbContext.New();
        Guid first = SeedChannel(db, "first");
        Guid second = SeedChannel(db, "second");
        SeedChannel(db, "third");
        ModerationController controller = Build(db);

        (await SwitchedOnAsync(db)).Should().BeEmpty("a new channel is off");

        await controller.SetMassBanOptIn(first.ToString(), new(true), CancellationToken.None);
        (await SwitchedOnAsync(db)).Should().Equal("first");

        await controller.SetMassBanOptIn(second.ToString(), new(true), CancellationToken.None);
        (await SwitchedOnAsync(db)).Should().Equal("first", "second");

        IActionResult off = await controller.SetMassBanOptIn(
            first.ToString(),
            new(false),
            CancellationToken.None
        );
        off.Should().BeOfType<NoContentResult>();
        (await SwitchedOnAsync(db)).Should().Equal("second");
    }

    [Fact]
    public async Task Switching_off_declines_what_still_waits_for_that_channel_only()
    {
        await using ApiTestDbContext db = ApiTestDbContext.New();
        Guid channelId = SeedChannel(db, "streamer");
        ModerationController controller = Build(db);

        await controller.SetMassBanOptIn(channelId.ToString(), new(true), CancellationToken.None);
        await _massBan
            .DidNotReceiveWithAnyArgs()
            .DeclineAsync(Guid.Empty, string.Empty, CancellationToken.None);

        await controller.SetMassBanOptIn(channelId.ToString(), new(false), CancellationToken.None);

        await _massBan
            .Received(1)
            .DeclineAsync(channelId, Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _massBan
            .DidNotReceive()
            .DeclineAsync(
                Arg.Is<Guid>(id => id != channelId),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
        await _eventBus
            .Received(2)
            .PublishAsync(
                Arg.Is<ChannelConfigChangedEvent>(change =>
                    change.BroadcasterId == channelId && change.Domain == "mass-bans"
                ),
                Arg.Any<CancellationToken>()
            );
    }
}
