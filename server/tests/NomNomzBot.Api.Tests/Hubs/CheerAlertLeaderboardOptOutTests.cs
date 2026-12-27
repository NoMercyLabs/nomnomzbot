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
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Alerts.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Widgets.Entities;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// Proves a viewer who opted out of the leaderboards is not ranked by a live cheer and not named by a saved
/// alert that is replayed after the opt-out.
/// </summary>
public sealed class CheerAlertLeaderboardOptOutTests
{
    private const string HiddenViewer = "u1";

    [Theory]
    [InlineData(HiddenViewer, true)]
    [InlineData("u2", false)]
    public async Task A_live_cheer_tells_only_the_overlays_to_leave_an_opted_out_viewer_off_the_ranking(
        string cheerer,
        bool hidden
    )
    {
        Guid channel = Guid.CreateVersion7();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        await OptOutAsync(db, channel);
        IDashboardNotifier dashboard = Substitute.For<IDashboardNotifier>();
        List<object> live = [];
        await dashboard.NotifyChannelAsync(
            channel.ToString(),
            "cheer",
            Arg.Do<object>(live.Add),
            Arg.Any<CancellationToken>(),
            userId: Arg.Any<string?>(),
            userDisplayName: Arg.Any<string?>(),
            source: Arg.Any<IDomainEvent?>()
        );
        IAlertQueueService alerts = Substitute.For<IAlertQueueService>();
        List<object> queued = [];
        await alerts.EnqueueAsync(
            channel,
            Arg.Any<string>(),
            "cheer",
            Arg.Do<object>(queued.Add),
            Arg.Any<CancellationToken>()
        );

        await new CheerBroadcastHandler(
            dashboard,
            db,
            Substitute.For<IWidgetNotifier>(),
            alerts,
            Substitute.For<IWidgetService>()
        ).HandleAsync(
            new()
            {
                BroadcasterId = channel,
                UserId = cheerer,
                UserDisplayName = "Viewer",
                Bits = 100,
                Message = string.Empty,
                IsAnonymous = false,
            }
        );

        ((CheerAlertDto)queued.Single()).LeaderboardHidden.Should().Be(hidden);
        // The viewer chat reads the dashboard push, so it must not say who opted out.
        ((CheerAlertDto)live.Single())
            .LeaderboardHidden.Should()
            .BeFalse();
    }

    [Fact]
    public async Task A_replay_after_the_opt_out_names_the_hidden_viewer_nowhere()
    {
        Guid channel = Guid.CreateVersion7();
        string eventId = Guid.CreateVersion7().ToString();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        await OptOutAsync(db, channel);
        db.Widgets.Add(
            new Widget
            {
                Id = Guid.NewGuid(),
                BroadcasterId = channel,
                Name = "Alert box",
                IsEnabled = true,
                EventSubscriptions = ["cheer", "hype_train_end"],
            }
        );
        db.RenderedAlertCaptures.AddRange(
            new RenderedAlertCapture
            {
                BroadcasterId = channel,
                EventType = "cheer",
                Payload = """{"userId":"u1","displayName":"Bramble","bits":100}""",
                ChannelEventId = eventId,
            },
            new RenderedAlertCapture
            {
                BroadcasterId = channel,
                EventType = "hype_train_end",
                Payload =
                    """{"total":1400,"topContributions":[{"userId":"u1","userDisplayName":"Bramble"},{"userId":"u2","userDisplayName":"Clover"}]}""",
                ChannelEventId = eventId,
            }
        );
        await db.SaveChangesAsync();
        IWidgetNotifier notifier = Substitute.For<IWidgetNotifier>();
        List<WidgetEventDto> sent = [];
        await notifier.SendWidgetEventAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Do<WidgetEventDto>(sent.Add),
            Arg.Any<CancellationToken>()
        );

        await new RenderedAlertReplayer(db, notifier).ResendAsync(
            channel,
            eventId,
            includeTts: true
        );

        WidgetEventDto replayed = sent.Single();
        replayed.EventType.Should().Be("hype_train_end");
        ((JsonElement)replayed.Data!)
            .GetRawText()
            .Should()
            .Be(
                """{"total":1400,"topContributions":[{"userId":"u2","userDisplayName":"Clover"}]}"""
            );
    }

    private static async Task OptOutAsync(WidgetTestDbContext db, Guid channel)
    {
        User person = new()
        {
            TwitchUserId = HiddenViewer,
            Username = "bramble",
            UsernameNormalized = "bramble",
            DisplayName = "Bramble",
        };
        db.Users.Add(person);
        db.LeaderboardOptOuts.Add(
            new()
            {
                BroadcasterId = channel,
                ViewerUserId = person.Id,
                ViewerTwitchUserId = HiddenViewer,
                OptedOutAt = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc),
            }
        );
        await db.SaveChangesAsync();
    }
}
