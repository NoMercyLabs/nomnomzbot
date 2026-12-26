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

using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Alerts.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Widgets.Entities;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// Proves the ban/timeout/unban broadcasters carry the GAP E3-2 hub-broadcast-layer enrichment additively on
/// <see cref="ModActionDto"/>, keyed off the MODERATED viewer (<c>TargetUserId</c>), not the moderator —
/// populated when the enricher has data, and <c>null</c> (never a crash) when it doesn't — AND fan the SAME
/// decorated dto to the overlays as a "ban"/"timeout"/"unban" event.
/// </summary>
public sealed class BanBroadcastHandlersTests
{
    [Fact]
    public async Task Ban_with_known_target_carries_the_enriched_fields()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        enricher
            .EnrichAsync(channel, "twitch", "target1", Arg.Any<CancellationToken>())
            .Returns(
                new HubUserEnrichment("Naughty", "https://cdn/avatar.png", "he/him", "Everyone")
            );
        UserBannedBroadcastHandler handler = new(
            notifier,
            enricher,
            db,
            widgets,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );
        DateTimeOffset occurredAt = DateTimeOffset.Parse("2026-08-31T12:00:00Z");

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                TargetUserId = "target1",
                TargetDisplayName = "Naughty",
                ModeratorUserId = "mod1",
                ModeratorDisplayName = "ModeratorMax",
                Reason = "spam",
                OccurredAt = occurredAt,
            }
        );

        await notifier
            .Received(1)
            .SendModActionAsync(
                channel.ToString(),
                Arg.Is<ModActionDto>(dto =>
                    dto.Action == "ban"
                    && dto.TargetUserId == "target1"
                    && dto.TargetDisplayName == "Naughty"
                    && dto.TargetAvatarUrl == "https://cdn/avatar.png"
                    && dto.TargetPronouns == "he/him"
                    && dto.TargetCommunityStanding == "Everyone"
                    && dto.ModeratorDisplayName == "ModeratorMax"
                    && dto.Timestamp == occurredAt
                    && dto.BroadcasterId == channel.ToString()
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_Kick_ban_and_timeout_name_Kick_as_the_platform_of_the_viewer()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        UserBannedBroadcastHandler ban = new(
            notifier,
            Substitute.For<IHubUserEnricher>(),
            db,
            Substitute.For<IWidgetNotifier>(),
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );
        UserTimedOutBroadcastHandler timeout = new(
            notifier,
            Substitute.For<IHubUserEnricher>(),
            db,
            Substitute.For<IWidgetNotifier>(),
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );

        await ban.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                Provider = "kick",
                TargetUserId = "222",
                TargetDisplayName = "Naughty",
                ModeratorUserId = "mod1",
            }
        );
        await timeout.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                Provider = "kick",
                TargetUserId = "222",
                TargetDisplayName = "Naughty",
                ModeratorUserId = "mod1",
                DurationSeconds = 600,
            }
        );

        foreach (string action in new[] { "ban", "timeout" })
            await notifier
                .Received(1)
                .SendModActionAsync(
                    channel.ToString(),
                    Arg.Is<ModActionDto>(dto =>
                        dto.Action == action
                        && dto.TargetUserId == "222"
                        && dto.TargetPlatform == "kick"
                    ),
                    Arg.Any<CancellationToken>()
                );
    }

    [Fact]
    public async Task Timeout_with_unknown_target_carries_null_enrichment_not_a_crash()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        enricher
            .EnrichAsync(channel, "twitch", "target2", Arg.Any<CancellationToken>())
            .Returns((HubUserEnrichment?)null);
        UserTimedOutBroadcastHandler handler = new(
            notifier,
            enricher,
            db,
            widgets,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                TargetUserId = "target2",
                TargetDisplayName = "Chatty",
                ModeratorUserId = "mod1",
                DurationSeconds = 600,
            }
        );

        await notifier
            .Received(1)
            .SendModActionAsync(
                channel.ToString(),
                Arg.Is<ModActionDto>(dto =>
                    dto.Action == "timeout"
                    && dto.DurationSeconds == 600
                    && dto.BroadcasterId == channel.ToString()
                    && dto.TargetDisplayName == null
                    && dto.TargetAvatarUrl == null
                    && dto.TargetPronouns == null
                    && dto.TargetCommunityStanding == null
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Unban_with_known_target_carries_the_enriched_fields()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        enricher
            .EnrichAsync(channel, "twitch", "target1", Arg.Any<CancellationToken>())
            .Returns(new HubUserEnrichment("Reformed", null, "they/them", null));
        UserUnbannedBroadcastHandler handler = new(
            notifier,
            enricher,
            db,
            widgets,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                TargetUserId = "target1",
                ModeratorUserId = "mod1",
            }
        );

        await notifier
            .Received(1)
            .SendModActionAsync(
                channel.ToString(),
                Arg.Is<ModActionDto>(dto =>
                    dto.Action == "unban"
                    && dto.TargetPronouns == "they/them"
                    && dto.TargetAvatarUrl == null
                    && dto.TargetCommunityStanding == null
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Ban_is_also_pushed_to_overlays_as_a_decorated_ban_event()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        enricher
            .EnrichAsync(channel, "twitch", "target1", Arg.Any<CancellationToken>())
            .Returns(
                new HubUserEnrichment("Naughty", "https://cdn/avatar.png", "he/him", "Everyone")
            );
        Widget widget = new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = channel,
            Name = "Mod log",
            IsEnabled = true,
            EventSubscriptions = ["ban"],
        };
        db.Widgets.Add(widget);
        await db.SaveChangesAsync();

        UserBannedBroadcastHandler handler = new(
            notifier,
            enricher,
            db,
            widgets,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                TargetUserId = "target1",
                TargetDisplayName = "Naughty",
                ModeratorUserId = "mod1",
                Reason = "spam",
            }
        );

        await widgets
            .Received(1)
            .BroadcastOverlayEventAsync(
                channel.ToString(),
                Arg.Is<OverlayEventDto>(evt =>
                    evt.Type == "ban"
                    && evt.Payload.Contains("\"action\":\"ban\"")
                    && evt.Payload.Contains("\"targetAvatarUrl\":\"https://cdn/avatar.png\"")
                    && evt.Payload.Contains("\"targetCommunityStanding\":\"Everyone\"")
                ),
                Arg.Any<CancellationToken>()
            );
        await widgets
            .Received(1)
            .SendWidgetEventAsync(
                channel.ToString(),
                widget.Id.ToString(),
                Arg.Is<WidgetEventDto>(evt =>
                    evt.EventType == "ban"
                    && evt.Data is ModActionDto
                    && ((ModActionDto)evt.Data!).TargetCommunityStanding == "Everyone"
                ),
                Arg.Any<CancellationToken>()
            );
    }
}
