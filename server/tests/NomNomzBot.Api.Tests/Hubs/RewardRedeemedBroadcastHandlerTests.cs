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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Domain.Widgets.Entities;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// Proves <see cref="RewardRedeemedBroadcastHandler"/> carries the GAP E3-2 hub-broadcast-layer enrichment
/// additively on <see cref="RewardRedeemedDto"/> — populated when the enricher has data, and <c>null</c> (never
/// a crash) when it doesn't — fans the SAME decorated dto to the overlays as a "reward_redeemed" event — and
/// (S058b) plays a subscribed widget's configured alert sound on the shared overlay audio bus, or stays silent
/// without error when none is configured.
/// </summary>
public sealed class RewardRedeemedBroadcastHandlerTests
{
    private static RewardRedeemedEvent Event(Guid channel, string? input = null) =>
        new()
        {
            BroadcasterId = channel,
            RewardId = "r1",
            RewardTitle = "Hydrate",
            RedemptionId = "red1",
            UserId = "u1",
            UserDisplayName = "Stoney",
            Cost = 100,
            UserInput = input,
        };

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "held viewer text")]
    public async Task Redemption_broadcasts_only_released_input_to_dashboard_and_overlays(
        bool held,
        string? expected
    )
    {
        Guid channel = Guid.CreateVersion7();
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        IHeldTextService heldText = Substitute.For<IHeldTextService>();
        heldText
            .IsTextHeldAsync(
                channel,
                "u1",
                "held viewer text",
                Arg.Any<CancellationToken>(),
                Arg.Any<DateTimeOffset?>()
            )
            .Returns(held);
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        RewardRedeemedBroadcastHandler handler = new(
            notifier,
            Substitute.For<IHubUserEnricher>(),
            db,
            widgets,
            Substitute.For<ISoundClipService>(),
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>(),
            heldText
        );

        await handler.HandleAsync(Event(channel, "held viewer text"));

        await notifier
            .Received(1)
            .SendRewardRedeemedAsync(
                channel.ToString(),
                Arg.Is<RewardRedeemedDto>(dto => dto.UserInput == expected),
                Arg.Any<CancellationToken>()
            );
        await widgets
            .Received(1)
            .BroadcastOverlayEventAsync(
                channel.ToString(),
                Arg.Is<OverlayEventDto>(overlay =>
                    held
                        ? !overlay.Payload.Contains("held viewer text", StringComparison.Ordinal)
                        : overlay.Payload.Contains("held viewer text", StringComparison.Ordinal)
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Redemption_with_known_viewer_carries_the_enriched_fields()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        ISoundClipService soundClips = Substitute.For<ISoundClipService>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        enricher
            .EnrichAsync(channel, "twitch", "u1", Arg.Any<CancellationToken>())
            .Returns(
                new HubUserEnrichment(
                    "Stoney",
                    "https://cdn/avatar.png",
                    "she/her",
                    "Vip",
                    "#FF4500"
                )
            );
        RewardRedeemedBroadcastHandler handler = new(
            notifier,
            enricher,
            db,
            widgets,
            soundClips,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );

        await handler.HandleAsync(Event(channel));

        await notifier
            .Received(1)
            .SendRewardRedeemedAsync(
                channel.ToString(),
                Arg.Is<RewardRedeemedDto>(dto =>
                    dto.AvatarUrl == "https://cdn/avatar.png"
                    && dto.Pronouns == "she/her"
                    && dto.CommunityStanding == "Vip"
                    && dto.UserColor == "#FF4500"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Redemption_with_unknown_viewer_carries_null_enrichment_not_a_crash()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        ISoundClipService soundClips = Substitute.For<ISoundClipService>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        enricher
            .EnrichAsync(channel, "twitch", "u1", Arg.Any<CancellationToken>())
            .Returns((HubUserEnrichment?)null);
        RewardRedeemedBroadcastHandler handler = new(
            notifier,
            enricher,
            db,
            widgets,
            soundClips,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );

        await handler.HandleAsync(Event(channel));

        await notifier
            .Received(1)
            .SendRewardRedeemedAsync(
                channel.ToString(),
                Arg.Is<RewardRedeemedDto>(dto =>
                    dto.AvatarUrl == null
                    && dto.Pronouns == null
                    && dto.CommunityStanding == null
                    && dto.UserColor == null
                ),
                Arg.Any<CancellationToken>()
            );
    }

    /// <summary>
    /// The regression this guards: the dashboard's live-pushed activity row used RedemptionId (Twitch's own
    /// redemption GUID) as its Replay-button id, but DashboardController.ReplayActivity and the underlying
    /// RenderedAlertCapture rows are keyed by the domain EventId — so every Replay click on a redemption that
    /// arrived live (never reloaded) 404'd even though a real capture existed, reported live as "redeemed
    /// Text-to-Speech Message... Nothing to replay for this event" right after the message was audibly spoken.
    /// </summary>
    [Fact]
    public async Task Redemption_dto_carries_the_domain_EventId_distinct_from_RedemptionId()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        ISoundClipService soundClips = Substitute.For<ISoundClipService>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        enricher
            .EnrichAsync(channel, "twitch", "u1", Arg.Any<CancellationToken>())
            .Returns((HubUserEnrichment?)null);
        RewardRedeemedEvent redemption = Event(channel);
        RewardRedeemedBroadcastHandler handler = new(
            notifier,
            enricher,
            db,
            widgets,
            soundClips,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );

        await handler.HandleAsync(redemption);

        await notifier
            .Received(1)
            .SendRewardRedeemedAsync(
                channel.ToString(),
                Arg.Is<RewardRedeemedDto>(dto =>
                    dto.EventId == redemption.EventId.ToString() && dto.EventId != dto.RedemptionId
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Redemption_is_also_pushed_to_overlays_as_a_decorated_reward_redeemed_event()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        ISoundClipService soundClips = Substitute.For<ISoundClipService>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        enricher
            .EnrichAsync(channel, "twitch", "u1", Arg.Any<CancellationToken>())
            .Returns(new HubUserEnrichment("Stoney", "https://cdn/avatar.png", "she/her", "Vip"));
        Widget widget = new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = channel,
            Name = "Redemption alert",
            IsEnabled = true,
            EventSubscriptions = ["reward_redeemed"],
        };
        db.Widgets.Add(widget);
        await db.SaveChangesAsync();

        RewardRedeemedBroadcastHandler handler = new(
            notifier,
            enricher,
            db,
            widgets,
            soundClips,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );

        await handler.HandleAsync(Event(channel));

        await widgets
            .Received(1)
            .BroadcastOverlayEventAsync(
                channel.ToString(),
                Arg.Is<OverlayEventDto>(evt =>
                    evt.Type == "reward_redeemed"
                    && evt.Payload.Contains("\"avatarUrl\":\"https://cdn/avatar.png\"")
                    && evt.Payload.Contains("\"communityStanding\":\"Vip\"")
                    && evt.Payload.Contains("\"rewardTitle\":\"Hydrate\"")
                ),
                Arg.Any<CancellationToken>()
            );
        await widgets
            .Received(1)
            .SendWidgetEventAsync(
                channel.ToString(),
                widget.Id.ToString(),
                Arg.Is<WidgetEventDto>(evt =>
                    evt.EventType == "reward_redeemed"
                    && evt.Data is RewardRedeemedDto
                    && ((RewardRedeemedDto)evt.Data!).CommunityStanding == "Vip"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Redemption_with_no_sound_configured_stays_silent_without_error()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        ISoundClipService soundClips = Substitute.For<ISoundClipService>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        enricher
            .EnrichAsync(channel, "twitch", "u1", Arg.Any<CancellationToken>())
            .Returns((HubUserEnrichment?)null);
        Widget widget = new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = channel,
            Name = "Redemption alert",
            IsEnabled = true,
            EventSubscriptions = ["reward_redeemed"],
            Settings = new() { ["soundClipId"] = "" },
        };
        db.Widgets.Add(widget);
        await db.SaveChangesAsync();

        RewardRedeemedBroadcastHandler handler = new(
            notifier,
            enricher,
            db,
            widgets,
            soundClips,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );

        await handler.HandleAsync(Event(channel));

        await soundClips
            .DidNotReceive()
            .ResolveForPlaybackAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<int?>(),
                Arg.Any<CancellationToken>()
            );
        await widgets
            .DidNotReceive()
            .PlaySoundAsync(
                Arg.Any<string>(),
                Arg.Any<PlaySoundPayload>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Redemption_with_a_configured_sound_pushes_the_resolved_clip_to_the_overlay_audio_bus()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        ISoundClipService soundClips = Substitute.For<ISoundClipService>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        enricher
            .EnrichAsync(channel, "twitch", "u1", Arg.Any<CancellationToken>())
            .Returns((HubUserEnrichment?)null);
        Widget widget = new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = channel,
            Name = "Redemption alert",
            IsEnabled = true,
            EventSubscriptions = ["reward_redeemed"],
            Settings = new() { ["soundClipId"] = "hydrate-ding" },
        };
        db.Widgets.Add(widget);
        await db.SaveChangesAsync();
        Guid clipId = Guid.CreateVersion7();
        soundClips
            .ResolveForPlaybackAsync(channel, "hydrate-ding", null, Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(new SoundPlaybackDto(clipId, "/sounds/clip.mp3?token=abc", 80, 1500))
            );

        RewardRedeemedBroadcastHandler handler = new(
            notifier,
            enricher,
            db,
            widgets,
            soundClips,
            Substitute.For<IAlertQueueService>(),
            Substitute.For<IWidgetService>()
        );

        await handler.HandleAsync(Event(channel));

        await widgets
            .Received(1)
            .PlaySoundAsync(
                channel.ToString(),
                Arg.Is<PlaySoundPayload>(p =>
                    p.PlaybackUrl == "/sounds/clip.mp3?token=abc"
                    && p.Volume == 80
                    && p.Handle == null
                ),
                Arg.Any<CancellationToken>()
            );
    }
}
