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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Sound;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// Proves a dispatched TTS utterance also reaches the <c>tts_caption</c> overlay surface: the handler routes a
/// <c>tts_speak</c> widget event carrying the spoken text/voice/user/duration to widgets subscribed to that type —
/// and only to those — closing the gap where <c>TtsDispatchService</c> host-played the audio but no caption
/// widget ever heard about the utterance.
/// </summary>
public sealed class TtsSpeakBroadcastHandlerTests
{
    [Fact]
    public async Task Dispatched_utterance_reaches_a_subscribed_widget_with_the_caption_payload()
    {
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        Widget caption = new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = channel,
            Name = "TTS caption",
            IsEnabled = true,
            EventSubscriptions = ["tts_speak"],
        };
        db.Widgets.Add(caption);
        await db.SaveChangesAsync();
        TtsSpeakBroadcastHandler handler = new(
            db,
            widgets,
            AudioPageOpen(),
            new ChannelAudioMixService(db),
            Substitute.For<IMusicDuckScheduler>(),
            Substitute.For<IOverlayAudioLane>(),
            NullLogger<TtsSpeakBroadcastHandler>.Instance
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                Text = "hello chat",
                VoiceId = "en-US-AvaNeural",
                Provider = "azure",
                CharacterCount = 10,
                DurationMs = 2500,
                RequestedByTwitchUserId = "u1",
                DispatchMode = "self_host",
                AudioUrl = "data:audio/mpeg;base64,AQIDBA==",
            }
        );

        // The anonymous payload carries exactly the fields the TTS overlay widget reads
        // (text/voice/user/durationMs/audioUrl) — audioUrl is null: the audio rides the raw TtsSpeak to the one
        // audio page, never the widget event, so a caption page cannot play it a second time.
        await widgets
            .Received(1)
            .SendWidgetEventAsync(
                channel.ToString(),
                caption.Id.ToString(),
                Arg.Is<WidgetEventDto>(evt =>
                    evt.EventType == "tts_speak" && PayloadMatches(evt.Data)
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task The_caption_names_the_viewer_by_display_name_not_by_user_id()
    {
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        Widget caption = new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = channel,
            Name = "TTS caption",
            IsEnabled = true,
            EventSubscriptions = ["tts_speak"],
        };
        db.Widgets.Add(caption);
        db.Users.Add(
            new()
            {
                TwitchUserId = "39863651",
                Username = "meeper",
                UsernameNormalized = "meeper",
                DisplayName = "Meeper",
            }
        );
        await db.SaveChangesAsync();
        TtsSpeakBroadcastHandler handler = new(
            db,
            widgets,
            AudioPageOpen(),
            new ChannelAudioMixService(db),
            Substitute.For<IMusicDuckScheduler>(),
            Substitute.For<IOverlayAudioLane>(),
            NullLogger<TtsSpeakBroadcastHandler>.Instance
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                Text = "hello chat",
                VoiceId = "en-US-AvaNeural",
                Provider = "azure",
                CharacterCount = 10,
                DurationMs = 2500,
                RequestedByTwitchUserId = "39863651",
                DispatchMode = "self_host",
            }
        );

        await widgets
            .Received(1)
            .SendWidgetEventAsync(
                channel.ToString(),
                caption.Id.ToString(),
                Arg.Is<WidgetEventDto>(evt => UserOf(evt.Data) == "Meeper"),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task The_caption_of_a_kick_line_names_the_kick_person_and_not_the_twitch_person_with_that_id()
    {
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using SqliteConnection connection = new("DataSource=:memory:");
        await connection.OpenAsync();
        await using AppDbContext db = new(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options
        );
        await db.Database.EnsureCreatedAsync();
        await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF;");
        Guid channel = Guid.CreateVersion7();
        Guid kickPerson = Guid.CreateVersion7();
        db.Widgets.Add(
            new Widget
            {
                Id = Guid.NewGuid(),
                BroadcasterId = channel,
                Name = "TTS caption",
                IsEnabled = true,
                EventSubscriptions = ["tts_speak"],
            }
        );
        db.Users.AddRange(
            new()
            {
                TwitchUserId = "4242",
                Username = "twitch_person",
                UsernameNormalized = "twitch_person",
                DisplayName = "Twitch Person",
            },
            new()
            {
                Id = kickPerson,
                Username = "kick_person",
                UsernameNormalized = "kick_person",
                DisplayName = "Kick Person",
                Platform = AuthEnums.Platform.Kick,
            }
        );
        db.UserIdentities.Add(
            new()
            {
                UserId = kickPerson,
                Provider = AuthEnums.Platform.Kick,
                ProviderUserId = "4242",
                ProviderUsername = "kick_person",
            }
        );
        await db.SaveChangesAsync();
        TtsSpeakBroadcastHandler handler = new(
            db,
            widgets,
            AudioPageOpen(),
            new ChannelAudioMixService(db),
            Substitute.For<IMusicDuckScheduler>(),
            Substitute.For<IOverlayAudioLane>(),
            NullLogger<TtsSpeakBroadcastHandler>.Instance
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                Text = "hello chat",
                VoiceId = "en-US-AvaNeural",
                Provider = "azure",
                CharacterCount = 10,
                DurationMs = 2500,
                RequestedByTwitchUserId = "4242",
                RequesterPlatform = AuthEnums.Platform.Kick,
                DispatchMode = "self_host",
            }
        );

        await widgets
            .Received(1)
            .SendWidgetEventAsync(
                channel.ToString(),
                Arg.Any<string>(),
                Arg.Is<WidgetEventDto>(evt => UserOf(evt.Data) == "Kick Person"),
                Arg.Any<CancellationToken>()
            );
    }

    private static string? UserOf(object? data) =>
        (data is null) switch
        {
            true => null,
            false => JsonSerializer
                .SerializeToElement(data, OverlayWireJson.Options)
                .GetProperty("user")
                .GetString(),
        };

    [Fact]
    public async Task Dispatched_utterance_stays_quiet_for_unsubscribed_widgets()
    {
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        Widget bystander = new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = channel,
            Name = "Follow alert",
            IsEnabled = true,
            EventSubscriptions = ["follow"],
        };
        db.Widgets.Add(bystander);
        await db.SaveChangesAsync();
        TtsSpeakBroadcastHandler handler = new(
            db,
            widgets,
            AudioPageOpen(),
            new ChannelAudioMixService(db),
            Substitute.For<IMusicDuckScheduler>(),
            Substitute.For<IOverlayAudioLane>(),
            NullLogger<TtsSpeakBroadcastHandler>.Instance
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                Text = "hello chat",
                VoiceId = "en-US-AvaNeural",
                Provider = "azure",
                CharacterCount = 10,
                DurationMs = 2500,
                RequestedByTwitchUserId = "u1",
                DispatchMode = "self_host",
            }
        );

        await widgets.DidNotReceiveWithAnyArgs().SendWidgetEventAsync(default!, default!, default!);
    }

    /// <summary>A presence registry whose audio page is open, so the caption has a page that really plays the line.</summary>
    private static IOverlayPresenceRegistry AudioPageOpen()
    {
        IOverlayPresenceRegistry presence = Substitute.For<IOverlayPresenceRegistry>();
        presence.GetTtsTarget(Arg.Any<Guid>()).Returns("audio-conn");
        return presence;
    }

    /// <summary>
    /// The caption shows only while an audio page is really playing the line: with no TTS page open the
    /// utterance reaches no widget, so the stream never shows words nobody hears.
    /// </summary>
    [Fact]
    public async Task With_no_audio_page_no_caption_reaches_a_subscribed_widget()
    {
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        db.Widgets.Add(
            new Widget
            {
                Id = Guid.NewGuid(),
                BroadcasterId = channel,
                Name = "TTS caption",
                IsEnabled = true,
                EventSubscriptions = ["tts_speak"],
            }
        );
        await db.SaveChangesAsync();
        IOverlayPresenceRegistry presence = Substitute.For<IOverlayPresenceRegistry>();
        presence.GetTtsTarget(channel).Returns((string?)null);
        TtsSpeakBroadcastHandler handler = new(
            db,
            widgets,
            presence,
            new ChannelAudioMixService(db),
            Substitute.For<IMusicDuckScheduler>(),
            Substitute.For<IOverlayAudioLane>(),
            NullLogger<TtsSpeakBroadcastHandler>.Instance
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                Text = "nobody hears this",
                VoiceId = "en-US-AvaNeural",
                Provider = "azure",
                CharacterCount = 17,
                DurationMs = 1000,
                RequestedByTwitchUserId = "u1",
                DispatchMode = "self_host",
                AudioUrl = "data:audio/mpeg;base64,AQIDBA==",
            }
        );

        await widgets.DidNotReceiveWithAnyArgs().SendWidgetEventAsync(default!, default!, default!);
    }

    /// <summary>Asserts the anonymous-typed payload's shape via its JSON form — the same fields the wire carries.</summary>
    private static bool PayloadMatches(object? data)
    {
        if (data is null)
            return false;
        JsonElement json = JsonSerializer.SerializeToElement(data, OverlayWireJson.Options);
        return json.GetProperty("text").GetString() == "hello chat"
            && json.GetProperty("voice").GetString() == "en-US-AvaNeural"
            && json.GetProperty("user").GetString() == ""
            && json.GetProperty("durationMs").GetInt32() == 2500
            && json.GetProperty("audioUrl").ValueKind == JsonValueKind.Null;
    }

    private static async Task<ILogger<TtsSpeakBroadcastHandler>> SpeakAsync(bool audioPageConnected)
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        IOverlayPresenceRegistry presence = Substitute.For<IOverlayPresenceRegistry>();
        presence.IsAudioSourceConnected(channel).Returns(audioPageConnected);
        presence.GetTtsTarget(channel).Returns(audioPageConnected ? "audio-conn" : null);
        ILogger<TtsSpeakBroadcastHandler> logger = Substitute.For<
            ILogger<TtsSpeakBroadcastHandler>
        >();

        TtsSpeakBroadcastHandler handler = new(
            db,
            Substitute.For<IWidgetNotifier>(),
            presence,
            new ChannelAudioMixService(db),
            Substitute.For<IMusicDuckScheduler>(),
            Substitute.For<IOverlayAudioLane>(),
            logger
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                Text = "is anyone listening",
                VoiceId = "en-US-AvaNeural",
                Provider = "azure",
                CharacterCount = 19,
                DurationMs = 1000,
                RequestedByTwitchUserId = "u1",
                DispatchMode = "self_host",
                AudioUrl = "data:audio/mpeg;base64,AAAA",
            }
        );
        return logger;
    }

    /// <summary>
    /// With no Audio Source page open the line plays nowhere. The dashboard learns it from the inbox item, so
    /// the handler logs the warning for the operator and sends no transient alert (it has no dashboard notifier).
    /// </summary>
    [Fact]
    public async Task An_utterance_with_no_audio_page_logs_one_warning()
    {
        ILogger<TtsSpeakBroadcastHandler> logger = await SpeakAsync(audioPageConnected: false);

        List<string> warnings = logger
            .ReceivedCalls()
            .Where(c =>
                c.GetMethodInfo().Name == "Log"
                && (LogLevel)c.GetArguments()[0]! == LogLevel.Warning
            )
            .Select(c => c.GetArguments()[2]!.ToString()!)
            .ToList();
        warnings.Should().ContainSingle().Which.Should().Contain("no TTS Caption page is open");
    }

    /// <summary>No warning when an Audio Source page IS connected, so the log does not cry wolf every utterance.</summary>
    [Fact]
    public async Task An_utterance_with_a_connected_audio_page_logs_no_warning()
    {
        ILogger<TtsSpeakBroadcastHandler> logger = await SpeakAsync(audioPageConnected: true);

        logger.ReceivedCalls().Should().BeEmpty();
    }

    /// <summary>
    /// S-REPLAY-TTS-PIPELINE-CORRELATION's done-when proof: a TTS utterance fired by a reward redemption's
    /// pipeline action chain (play_tts) carries the redemption's own ChannelEvent id all the way through
    /// TtsSpeakRequest → TtsDispatchService → TtsUtteranceDispatchedEvent, so the capture this handler writes
    /// for the <c>tts_speak</c> push is queryable by that SAME id — the real join a Replay lookup needs, not
    /// a fuzzy time-window match.
    /// </summary>
    [Fact]
    public async Task Pipeline_triggered_utterance_captures_the_triggering_redemptions_ChannelEventId()
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        Guid redemptionEventId = Guid.CreateVersion7();
        string channelEventId = redemptionEventId.ToString();

        db.Widgets.Add(
            new Widget
            {
                Id = Guid.NewGuid(),
                BroadcasterId = channel,
                Name = "TTS caption",
                IsEnabled = true,
                EventSubscriptions = ["tts_speak"],
            }
        );
        await db.SaveChangesAsync();

        TtsSpeakBroadcastHandler handler = new(
            db,
            Substitute.For<IWidgetNotifier>(),
            AudioPageOpen(),
            new ChannelAudioMixService(db),
            Substitute.For<IMusicDuckScheduler>(),
            Substitute.For<IOverlayAudioLane>(),
            NullLogger<TtsSpeakBroadcastHandler>.Instance
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                Text = "thanks for the redemption",
                VoiceId = "en-US-AvaNeural",
                Provider = "azure",
                CharacterCount = 26,
                DurationMs = 3000,
                RequestedByTwitchUserId = "u1",
                DispatchMode = "self_host",
                AudioUrl = "data:audio/mpeg;base64,AQIDBA==",
                ChannelEventId = channelEventId,
            }
        );

        RenderedAlertCapture capture = await db.RenderedAlertCaptures.SingleAsync(c =>
            c.BroadcasterId == channel && c.EventType == "tts_speak"
        );
        capture.ChannelEventId.Should().Be(channelEventId);
    }

    /// <summary>
    /// The other half of the done-when proof: a standalone chat-command utterance (no triggering
    /// ChannelEvent — a free <c>!tts</c> never logs one) still correctly captures with a null
    /// ChannelEventId, not an invented/approximated correlation.
    /// </summary>
    [Fact]
    public async Task Chat_command_triggered_utterance_captures_a_null_ChannelEventId()
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();

        db.Widgets.Add(
            new Widget
            {
                Id = Guid.NewGuid(),
                BroadcasterId = channel,
                Name = "TTS caption",
                IsEnabled = true,
                EventSubscriptions = ["tts_speak"],
            }
        );
        await db.SaveChangesAsync();

        TtsSpeakBroadcastHandler handler = new(
            db,
            Substitute.For<IWidgetNotifier>(),
            AudioPageOpen(),
            new ChannelAudioMixService(db),
            Substitute.For<IMusicDuckScheduler>(),
            Substitute.For<IOverlayAudioLane>(),
            NullLogger<TtsSpeakBroadcastHandler>.Instance
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = channel,
                Text = "hello chat",
                VoiceId = "en-US-AvaNeural",
                Provider = "azure",
                CharacterCount = 10,
                DurationMs = 2500,
                RequestedByTwitchUserId = "u1",
                DispatchMode = "self_host",
                AudioUrl = "data:audio/mpeg;base64,AQIDBA==",
            }
        );

        RenderedAlertCapture capture = await db.RenderedAlertCaptures.SingleAsync(c =>
            c.BroadcasterId == channel && c.EventType == "tts_speak"
        );
        capture.ChannelEventId.Should().BeNull();
    }
}
