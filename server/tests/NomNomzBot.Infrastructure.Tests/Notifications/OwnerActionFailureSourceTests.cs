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
using Microsoft.Extensions.Time.Testing;
using Newtonsoft.Json;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Domain.CustomCode.Entities;
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Notifications.Sources;

namespace NomNomzBot.Infrastructure.Tests.Notifications;

/// <summary>
/// An action that failed (an announcement that never reached chat) must reach the streamer's inbox naming
/// who ran it and why it failed, never with internal text, and link to the thing itself. Repeats fold into
/// one item. A failure is gone once dismissed or after a day, and another channel's failures never show.
/// </summary>
public sealed class OwnerActionFailureSourceTests
{
    private static readonly Guid Channel = Guid.Parse("0192b000-0000-7000-8000-000000000c01");
    private static readonly Guid OtherChannel = Guid.Parse("0192b000-0000-7000-8000-000000000c02");
    private static readonly Guid Hexagon = Guid.Parse("0192b000-0000-7000-8000-00000000a001");
    private static readonly Guid OtherThing = Guid.Parse("0192b000-0000-7000-8000-00000000a002");
    private static readonly DateTime T0 = new(2026, 10, 8, 18, 0, 0, DateTimeKind.Utc);

    private static EventJournal Failure(
        Guid channelId,
        long position,
        DateTime occurredAt,
        string actionType,
        string error,
        string? errorCode = null,
        string caller = "BSOD",
        string source = "widget",
        Guid? callerId = null
    ) =>
        new()
        {
            EventId = Guid.NewGuid(),
            BroadcasterId = channelId,
            StreamPosition = position,
            EventType = "OwnerActionFailedEvent",
            EventVersion = 1,
            Source = "domain",
            Payload = JsonConvert.SerializeObject(
                new
                {
                    ActionType = actionType,
                    Caller = caller,
                    Source = source,
                    CallerId = callerId,
                    Error = error,
                    ErrorCode = errorCode,
                }
            ),
            Metadata = "{}",
            OccurredAt = occurredAt,
            RecordedAt = occurredAt,
        };

    private static async Task<List<ActionRequiredItemDto>> ItemsAsync(
        ActionRequiredInboxServiceTestDbContext db,
        string[]? dismissed = null
    )
    {
        OwnerActionFailureSource source = new(db, new FakeTimeProvider(T0.AddHours(2)));
        Result<List<ActionRequiredItemDto>> result = await source.GetItemsAsync(
            Channel,
            new HashSet<string>(dismissed ?? [])
        );
        result.IsSuccess.Should().BeTrue();
        return result.Value;
    }

    private static Widget NamedWidget(Guid id, string name) =>
        new()
        {
            Id = id,
            BroadcasterId = Channel,
            Name = name,
        };

    // A widget row needs its channel row: the foreign key is enforced on SQLite.
    private static ActionRequiredInboxServiceTestDbContext DbWithWidgets(params Widget[] widgets)
    {
        ActionRequiredInboxServiceTestDbContext db = ActionRequiredInboxServiceTestDbContext.New();
        db.Channels.Add(
            new()
            {
                Id = Channel,
                OwnerUserId = Guid.NewGuid(),
                Name = "streamer",
                NameNormalized = "streamer",
                TwitchChannelId = "100",
            }
        );
        db.Widgets.AddRange(widgets);
        return db;
    }

    private static async Task<ActionRequiredItemDto> OnlyItemAsync(
        ActionRequiredInboxServiceTestDbContext db
    ) => (await ItemsAsync(db)).Should().ContainSingle().Subject;

    [Fact]
    public async Task A_failed_widget_announcement_names_the_widget_and_links_to_that_widget()
    {
        ActionRequiredInboxServiceTestDbContext db = DbWithWidgets(
            NamedWidget(Hexagon, "Hexagon Backdrop")
        );
        EventJournal mine = Failure(
            Channel,
            1,
            T0,
            "announce",
            "announce could not be delivered: This action was not sanctioned: x",
            caller: "Hexagon Backdrop",
            callerId: Hexagon
        );
        db.EventJournals.AddRange(mine, Failure(OtherChannel, 1, T0, "announce", "other channel"));
        await db.SaveChangesAsync();

        ActionRequiredItemDto item = await OnlyItemAsync(db);

        item.Id.Should().Be($"owner-action-failed:{mine.EventId}");
        item.Kind.Should().Be("owner_action_failed");
        item.Severity.Should().Be("warning");
        item.TitleKey.Should().Be("attention_action_failed_widget_title");
        item.MessageKey.Should().Be("attention_action_failed_unknown_message");
        item.Parameters.Should()
            .BeEquivalentTo(
                new Dictionary<string, string>
                {
                    ["action"] = "announce",
                    ["caller"] = "Hexagon Backdrop",
                }
            );
        item.DeepLinkRoute.Should().Be($"overlays?id={OwnedIdCodec.Encode(Hexagon)}");
        item.DetectedAt.Should().Be(T0);
    }

    [Theory]
    [InlineData("NO_ACTIVE_DEVICE", "no_device")]
    [InlineData("INVALID_STATE", "player_state")]
    [InlineData("PROVIDER_NOT_CONNECTED", "not_connected")]
    [InlineData("no_token", "not_connected")]
    [InlineData("CAPABILITY_UNSUPPORTED", "unsupported")]
    [InlineData("missing_scope", "permission")]
    [InlineData("FORBIDDEN", "permission")]
    [InlineData("PREMIUM_REQUIRED", "premium")]
    [InlineData("rate_limited", "rate_limited")]
    [InlineData("TIMED_OUT", "timeout")]
    [InlineData("transport", "unreachable")]
    [InlineData("NOT_FOUND", "not_found")]
    [InlineData("VALIDATION_FAILED", "settings")]
    [InlineData("WIDGET_NOT_OPEN", "overlay_closed")]
    [InlineData("PIPELINE_ONLY", "pipeline_only")]
    [InlineData("SOMETHING_NEW", "unknown")]
    public async Task A_known_code_picks_the_words_that_explain_it(string code, string cause)
    {
        ActionRequiredInboxServiceTestDbContext db = ActionRequiredInboxServiceTestDbContext.New();
        db.EventJournals.Add(Failure(Channel, 1, T0, "announce", "raw text", code));
        await db.SaveChangesAsync();

        ActionRequiredItemDto item = await OnlyItemAsync(db);

        item.MessageKey.Should().Be($"attention_action_failed_{cause}_message");
    }

    [Fact]
    public async Task An_older_event_with_the_code_as_its_error_still_gets_the_plain_words()
    {
        ActionRequiredInboxServiceTestDbContext db = ActionRequiredInboxServiceTestDbContext.New();
        db.EventJournals.Add(
            Failure(Channel, 1, T0, "music_play_pause", "NO_ACTIVE_DEVICE", caller: "automation")
        );
        await db.SaveChangesAsync();

        ActionRequiredItemDto item = await OnlyItemAsync(db);

        item.TitleKey.Should().Be("attention_action_failed_automation_title");
        item.MessageKey.Should().Be("attention_action_failed_no_device_message");
        item.DeepLinkRoute.Should().Be("music/now-playing");
    }

    [Theory]
    [InlineData("script", "script", "script_unnamed", "scripts")]
    [InlineData("dashboard", "dashboard", "dashboard", "overlays")]
    [InlineData("timer", "binding", "timer", "triggers-timers/timers")]
    [InlineData("reward", "binding", "reward", "channel-points")]
    [InlineData("event", "binding", "event", "event-responses/responses")]
    [InlineData("chat_filter", "binding", "trigger", "pipelines")]
    [InlineData("automation", "automation", "automation", "api-devices")]
    public async Task Each_kind_of_caller_has_its_own_title_and_page(
        string caller,
        string source,
        string who,
        string route
    )
    {
        ActionRequiredInboxServiceTestDbContext db = ActionRequiredInboxServiceTestDbContext.New();
        db.EventJournals.Add(
            Failure(Channel, 1, T0, "announce", "raw text", caller: caller, source: source)
        );
        await db.SaveChangesAsync();

        ActionRequiredItemDto item = await OnlyItemAsync(db);

        item.TitleKey.Should().Be($"attention_action_failed_{who}_title");
        item.DeepLinkRoute.Should().Be(route);
    }

    [Fact]
    public async Task A_failed_script_action_names_the_script_and_links_to_that_script()
    {
        ActionRequiredInboxServiceTestDbContext db = ActionRequiredInboxServiceTestDbContext.New();
        db.CodeScripts.Add(
            new CodeScript
            {
                Id = OtherThing,
                BroadcasterId = Channel,
                Name = "Lurk counter",
            }
        );
        db.EventJournals.Add(
            Failure(
                Channel,
                1,
                T0,
                "announce",
                "raw text",
                caller: "script",
                source: "script",
                callerId: OtherThing
            )
        );
        await db.SaveChangesAsync();

        ActionRequiredItemDto item = await OnlyItemAsync(db);

        item.TitleKey.Should().Be("attention_action_failed_script_title");
        item.Parameters.Should().Contain("caller", "Lurk counter");
        item.DeepLinkRoute.Should().Be($"scripts?script={OwnedIdCodec.Encode(OtherThing)}");
    }

    [Fact]
    public async Task An_older_widget_event_finds_the_widget_by_its_name()
    {
        ActionRequiredInboxServiceTestDbContext db = DbWithWidgets(NamedWidget(Hexagon, "BSOD"));
        db.EventJournals.Add(Failure(Channel, 1, T0, "announce", "raw text"));
        await db.SaveChangesAsync();

        ActionRequiredItemDto item = await OnlyItemAsync(db);

        item.DeepLinkRoute.Should().Be($"overlays?id={OwnedIdCodec.Encode(Hexagon)}");
    }

    [Fact]
    public async Task Two_widgets_with_the_same_name_link_to_the_list()
    {
        ActionRequiredInboxServiceTestDbContext db = DbWithWidgets(
            NamedWidget(Hexagon, "BSOD"),
            NamedWidget(OtherThing, "BSOD")
        );
        db.EventJournals.Add(Failure(Channel, 1, T0, "announce", "raw text"));
        await db.SaveChangesAsync();

        ActionRequiredItemDto item = await OnlyItemAsync(db);

        item.DeepLinkRoute.Should().Be("overlays");
    }

    [Fact]
    public async Task A_widget_that_no_longer_exists_links_to_the_list()
    {
        ActionRequiredInboxServiceTestDbContext db = ActionRequiredInboxServiceTestDbContext.New();
        db.EventJournals.Add(Failure(Channel, 1, T0, "announce", "raw text", callerId: Hexagon));
        await db.SaveChangesAsync();

        ActionRequiredItemDto item = await OnlyItemAsync(db);

        item.DeepLinkRoute.Should().Be("overlays");
    }

    [Fact]
    public async Task An_older_raid_recap_failure_says_the_overlay_was_not_open()
    {
        ActionRequiredInboxServiceTestDbContext db = ActionRequiredInboxServiceTestDbContext.New();
        db.EventJournals.Add(
            Failure(
                Channel,
                1,
                T0,
                "show_raid_recap",
                "no browser source has the widget open",
                caller: "Raid starting",
                source: "pipeline"
            )
        );
        await db.SaveChangesAsync();

        ActionRequiredItemDto item = await OnlyItemAsync(db);

        item.TitleKey.Should().Be("attention_action_failed_raid_title");
        item.MessageKey.Should().Be("attention_action_failed_overlay_closed_message");
    }

    [Fact]
    public async Task Repeats_of_one_action_by_one_caller_fold_and_dismiss_together()
    {
        ActionRequiredInboxServiceTestDbContext db = ActionRequiredInboxServiceTestDbContext.New();
        EventJournal first = Failure(Channel, 1, T0, "announce", "first");
        EventJournal second = Failure(Channel, 2, T0.AddMinutes(5), "announce", "second");
        db.EventJournals.AddRange(
            first,
            second,
            Failure(Channel, 3, T0.AddMinutes(6), "tts_synthesize", "other action")
        );
        await db.SaveChangesAsync();
        OwnerActionFailureSource source = new(db, new FakeTimeProvider(T0.AddHours(2)));
        string foldedId = $"owner-action-failed:{second.EventId}";

        List<ActionRequiredItemDto> items = await ItemsAsync(db);
        Result<List<string>> keys = await source.ResolveDismissalKeysAsync(Channel, foldedId);

        items.Should().HaveCount(2);
        items.Single(item => item.Id == foldedId).Count.Should().Be(2);
        keys.Value.Should().BeEquivalentTo($"owner-action-failed:{first.EventId}", foldedId);
        (await ItemsAsync(db, [.. keys.Value])).Should().ContainSingle();
    }

    private static EventJournal ObsDown(Guid channelId, long position, DateTime occurredAt) =>
        Failure(
            channelId,
            position,
            occurredAt,
            "obs_scene_switch",
            "No OBS bridge is connected for this channel.",
            "OBS_BRIDGE_OFFLINE"
        );

    private static EventJournal Reconnected(
        Guid channelId,
        long position,
        DateTime occurredAt,
        string eventType,
        string payload
    ) =>
        new()
        {
            EventId = Guid.NewGuid(),
            BroadcasterId = channelId,
            StreamPosition = position,
            EventType = eventType,
            EventVersion = 1,
            Source = "domain",
            Payload = payload,
            Metadata = "{}",
            OccurredAt = occurredAt,
            RecordedAt = occurredAt,
        };

    [Fact]
    public async Task Three_failures_while_obs_is_not_connected_are_one_notice_with_count_3_linked_to_obs()
    {
        ActionRequiredInboxServiceTestDbContext db = ActionRequiredInboxServiceTestDbContext.New();
        db.EventJournals.AddRange(
            ObsDown(Channel, 1, T0),
            ObsDown(Channel, 2, T0.AddMinutes(1)),
            ObsDown(Channel, 3, T0.AddMinutes(2)),
            ObsDown(OtherChannel, 1, T0)
        );
        await db.SaveChangesAsync();

        ActionRequiredItemDto item = (await ItemsAsync(db)).Should().ContainSingle().Subject;

        item.Id.Should().Be("owner-action-failed:obs-not-connected");
        item.Kind.Should().Be("obs_not_connected");
        item.TitleKey.Should().Be("attention_obs_not_connected_title");
        item.MessageKey.Should().Be("attention_obs_not_connected_message");
        item.Count.Should().Be(3);
        item.DeepLinkRoute.Should().Be("obs");
        item.DetectedAt.Should().Be(T0.AddMinutes(2));
    }

    [Fact]
    public async Task A_failure_that_is_not_about_a_missing_obs_connection_stays_its_own_warning_beside_the_notice()
    {
        ActionRequiredInboxServiceTestDbContext db = ActionRequiredInboxServiceTestDbContext.New();
        db.EventJournals.AddRange(
            ObsDown(Channel, 1, T0),
            ObsDown(Channel, 2, T0.AddMinutes(1)),
            Failure(Channel, 3, T0.AddMinutes(2), "obs_input_mute", "Input not found")
        );
        await db.SaveChangesAsync();

        List<ActionRequiredItemDto> items = await ItemsAsync(db);

        items
            .Select(i => i.Kind)
            .Should()
            .BeEquivalentTo("obs_not_connected", "owner_action_failed");
        items.Single(i => i.Kind == "obs_not_connected").Count.Should().Be(2);
    }

    [Theory]
    [InlineData("ObsConnectionEstablishedEvent", "{\"Streaming\":false,\"Recording\":false}")]
    [InlineData("ObsBridgeStateChangedEvent", "{\"InstanceCount\":1,\"HasLeader\":true}")]
    public async Task The_notice_clears_when_obs_connects_again_and_a_later_failure_brings_it_back(
        string eventType,
        string payload
    )
    {
        ActionRequiredInboxServiceTestDbContext db = ActionRequiredInboxServiceTestDbContext.New();
        db.EventJournals.AddRange(
            ObsDown(Channel, 1, T0),
            ObsDown(Channel, 2, T0.AddMinutes(1)),
            Reconnected(Channel, 3, T0.AddMinutes(5), eventType, payload)
        );
        await db.SaveChangesAsync();
        (await ItemsAsync(db)).Should().BeEmpty();

        db.EventJournals.Add(ObsDown(Channel, 4, T0.AddMinutes(9)));
        await db.SaveChangesAsync();

        (await ItemsAsync(db)).Should().ContainSingle().Which.Count.Should().Be(1);
    }

    [Fact]
    public async Task A_bridge_that_left_does_not_count_as_a_reconnect()
    {
        ActionRequiredInboxServiceTestDbContext db = ActionRequiredInboxServiceTestDbContext.New();
        db.EventJournals.AddRange(
            ObsDown(Channel, 1, T0),
            Reconnected(
                Channel,
                2,
                T0.AddMinutes(5),
                "ObsBridgeStateChangedEvent",
                "{\"InstanceCount\":0,\"HasLeader\":false}"
            )
        );
        await db.SaveChangesAsync();

        (await ItemsAsync(db)).Should().ContainSingle().Which.Count.Should().Be(1);
    }

    [Fact]
    public async Task Dismissing_the_notice_dismisses_every_failure_it_folded_and_a_new_one_shows_again()
    {
        ActionRequiredInboxServiceTestDbContext db = ActionRequiredInboxServiceTestDbContext.New();
        EventJournal first = ObsDown(Channel, 1, T0);
        EventJournal second = ObsDown(Channel, 2, T0.AddMinutes(1));
        db.EventJournals.AddRange(first, second);
        await db.SaveChangesAsync();
        OwnerActionFailureSource source = new(db, new FakeTimeProvider(T0.AddHours(2)));

        Result<List<string>> keys = await source.ResolveDismissalKeysAsync(
            Channel,
            "owner-action-failed:obs-not-connected"
        );

        keys.Value.Should()
            .BeEquivalentTo(
                $"owner-action-failed:{first.EventId}",
                $"owner-action-failed:{second.EventId}"
            );
        db.EventJournals.Add(ObsDown(Channel, 3, T0.AddMinutes(30)));
        await db.SaveChangesAsync();
        (await ItemsAsync(db, [.. keys.Value])).Should().ContainSingle().Which.Count.Should().Be(1);
    }

    [Fact]
    public void A_connect_signal_refreshes_the_inbox_so_the_notice_clears_live()
    {
        OwnerActionFailureSource source = new(
            ActionRequiredInboxServiceTestDbContext.New(),
            new FakeTimeProvider(T0)
        );

        source
            .InvalidatingEventTypes.Should()
            .Contain([
                "OwnerActionFailedEvent",
                "ObsConnectionEstablishedEvent",
                "ObsBridgeStateChangedEvent",
            ]);
    }

    [Fact]
    public async Task A_failure_older_than_24_hours_is_gone()
    {
        ActionRequiredInboxServiceTestDbContext db = ActionRequiredInboxServiceTestDbContext.New();
        db.EventJournals.Add(Failure(Channel, 1, T0.AddHours(-23), "obs_input_mute", "stale"));
        await db.SaveChangesAsync();

        (await ItemsAsync(db)).Should().BeEmpty();
    }
}
