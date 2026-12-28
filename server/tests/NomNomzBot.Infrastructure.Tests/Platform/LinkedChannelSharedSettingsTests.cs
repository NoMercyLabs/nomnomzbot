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
using NomNomzBot.Application.Abstractions.Platform;
using NomNomzBot.Application.Abstractions.RateLimiting;
using NomNomzBot.Application.Assets.Services;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Commands.Events;
using NomNomzBot.Domain.Engagement.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Engagement;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Sandbox;
using NomNomzBot.Infrastructure.Tests.Egress;
using NomNomzBot.Infrastructure.Widgets.EventHandlers;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Platform;

/// <summary>
/// Greetings, voice triggers, feature switches and approved hosts are saved once per streamer. The YouTube chat
/// uses those of the main channel, answers in its own chat, and never uses those of another streamer.
/// </summary>
public sealed class LinkedChannelSharedSettingsTests : IDisposable
{
    private const string Host = "hooks.example.com";
    private const string LinkPreview = "use_link_preview";

    private readonly LinkedChannelsDatabase _database = new();
    private readonly IEventBus _events = Substitute.For<IEventBus>();

    public void Dispose() => _database.Dispose();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_linked_chat_greets_in_its_own_chat_when_the_main_channel_greets(bool isMain)
    {
        await using AppDbContext db = _database.NewContext();
        db.EngagementConfigs.Add(
            new() { BroadcasterId = Holder(isMain), FirstTimeChatterEnabled = true }
        );
        await db.SaveChangesAsync();
        EngagementService engagement = new(db, _events, Substitute.For<ICooldownManager>());

        await engagement.OnChatActivityAsync(
            LinkedChannelsDatabase.YouTube,
            new(Guid.CreateVersion7(), "UC-1", "Viewer", "stream-1", DateTime.UtcNow)
        );

        Published<FirstTimeChatterDetectedEvent>()
            .Select(greeting => greeting.BroadcasterId)
            .Should()
            .Equal(WhenMain(isMain));
        (await db.ViewerEngagementStates.Select(state => state.BroadcasterId).ToListAsync())
            .Should()
            .Equal(WhenMain(isMain));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_linked_listener_fires_the_voice_trigger_of_the_main_channel(bool isMain)
    {
        await using AppDbContext db = _database.NewContext();
        db.VoiceTriggers.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Holder(isMain),
                Word = "technically",
                IsEnabled = true,
                CurrentCount = 4,
            }
        );
        await db.SaveChangesAsync();
        VoiceTriggerService triggers = new(
            db,
            Substitute.For<IChannelAssetService>(),
            _events,
            TimeProvider.System
        );

        Result<VoiceTriggerReportResultDto> heard = await triggers.ReportAsync(
            LinkedChannelsDatabase.YouTube,
            "well, technically yes"
        );

        heard.IsSuccess.Should().BeTrue(heard.ErrorMessage);
        (await db.VoiceTriggers.SingleAsync()).CurrentCount.Should().Be(isMain ? 5 : 4);
        Published<VoiceTriggerFiredEvent>()
            .Select(fired => fired.BroadcasterId)
            .Should()
            .Equal(WhenMain(isMain));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_trigger_of_a_linked_chat_reaches_the_widget_of_the_main_channel(bool isMain)
    {
        Widget widget = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = Holder(isMain),
            Name = "alerts",
            IsEnabled = true,
            EventSubscriptions = ["voice_trigger"],
        };
        await using AppDbContext db = _database.NewContext();
        db.Widgets.Add(widget);
        await db.SaveChangesAsync();
        IWidgetEventNotifier overlay = Substitute.For<IWidgetEventNotifier>();
        VoiceTriggerWidgetEventHandler handler = new(db, overlay);

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = LinkedChannelsDatabase.YouTube,
                OccurredAt = DateTimeOffset.UtcNow,
                VoiceTriggerId = Guid.CreateVersion7(),
                Word = "technically",
                NewCount = 5,
            }
        );

        (Guid Channel, Guid Widget)[] sent =
        [
            .. overlay
                .ReceivedCalls()
                .Select(call => call.GetArguments())
                .Select(arguments => ((Guid)arguments[0]!, (Guid)arguments[1]!)),
        ];
        (Guid, Guid)[] expected = isMain switch
        {
            true => [(LinkedChannelsDatabase.Twitch, widget.Id)],
            false => [],
        };
        sent.Should().Equal(expected);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_linked_channel_has_the_feature_switches_of_the_main_channel(bool isMain)
    {
        await using (AppDbContext seed = _database.NewContext())
        {
            seed.ChannelFeatures.Add(
                new()
                {
                    BroadcasterId = Holder(isMain),
                    FeatureKey = LinkPreview,
                    IsEnabled = true,
                }
            );
            await seed.SaveChangesAsync();
        }
        await using AppDbContext db = _database.NewRequestContext(LinkedChannelsDatabase.YouTube);
        FeatureService features = new(
            db,
            TimeProvider.System,
            _events,
            Substitute.For<IFeatureFlagService>()
        );

        bool isOn = await features.IsFeatureEnabledAsync(
            LinkedChannelsDatabase.YouTube.ToString(),
            LinkPreview
        );

        isOn.Should().Be(isMain);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_linked_channel_reaches_the_approved_hosts_of_the_main_channel(bool isMain)
    {
        await using AppDbContext db = _database.NewRequestContext(LinkedChannelsDatabase.YouTube);
        db.HttpEgressAllowlists.Add(ApprovedHosts.Row(Holder(isMain), Host));
        await db.SaveChangesAsync();

        Result<Guid> approved = await EgressHostAllowlist.CheckAsync(
            db,
            LinkedChannelsDatabase.YouTube,
            Host,
            CancellationToken.None
        );

        approved.IsSuccess.Should().Be(isMain);
    }

    private static Guid Holder(bool isMain) =>
        isMain ? LinkedChannelsDatabase.Twitch : LinkedChannelsDatabase.UnlinkedYouTube;

    // The answer goes to the chat it came from; a stranger's setting gives no answer.
    private static Guid[] WhenMain(bool isMain) => isMain ? [LinkedChannelsDatabase.YouTube] : [];

    private List<TEvent> Published<TEvent>() =>
        [.. _events.ReceivedCalls().SelectMany(call => call.GetArguments()).OfType<TEvent>()];
}
