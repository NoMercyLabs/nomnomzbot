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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Sound;
using NomNomzBot.Infrastructure.Sound.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// A <c>play_sound</c> step's <c>handle</c> names the playing sound so a later <c>stop_sound</c> can stop just
/// that one. The handle has to survive the whole route: step, playback dto, overlay adapter, overlay payload.
/// </summary>
public sealed class PlaySoundHandleRoutingTests
{
    private static readonly Guid Channel = Guid.Parse("019f2b00-1111-7000-8000-000000000001");
    private static readonly Guid Kick = Guid.Parse("019f2b00-1111-7000-8000-000000000002");

    private readonly IChannelRegistry _channels = Substitute.For<IChannelRegistry>();

    [Fact]
    public async Task The_handle_of_a_play_sound_step_reaches_the_overlay_payload()
    {
        ISoundClipService clips = Substitute.For<ISoundClipService>();
        clips
            .ResolveForPlaybackAsync(
                Channel,
                "airhorn",
                Arg.Any<int?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new SoundPlaybackDto(Guid.NewGuid(), "/clip.mp3", 80, 0)));
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        OverlayAudioLane lane = new(TimeProvider.System);
        PlaySoundAction action = new(
            clips,
            new SoundClipOverlayNotifierAdapter(widgets, lane, _channels),
            lane,
            _channels
        );

        ActionResult result = await action.ExecuteAsync(
            new()
            {
                BroadcasterId = Channel,
                TriggeredByUserId = "viewer-9",
                TriggeredByDisplayName = "viewer",
                MessageId = "m1",
                RawMessage = "!airhorn",
                CancellationToken = default,
            },
            new()
            {
                Type = "play_sound",
                Parameters = new Dictionary<string, JsonElement>
                {
                    ["clip"] = JsonSerializer.SerializeToElement("airhorn"),
                    ["handle"] = JsonSerializer.SerializeToElement("x"),
                },
            }
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        PlaySoundPayload sent = widgets
            .ReceivedCalls()
            .SelectMany(call => call.GetArguments())
            .OfType<PlaySoundPayload>()
            .Single();
        sent.Handle.Should().Be("x");
        sent.PlaybackUrl.Should().Be("/clip.mp3");
        sent.Volume.Should().Be(80);
    }

    [Fact]
    public async Task A_synced_play_sound_step_reaches_the_audio_page_as_a_synced_payload()
    {
        ISoundClipService clips = Substitute.For<ISoundClipService>();
        clips
            .ResolveForPlaybackAsync(
                Channel,
                "crash",
                Arg.Any<int?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new SoundPlaybackDto(Guid.NewGuid(), "/crash.mp3", 80, 0)));
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        OverlayAudioLane lane = new(TimeProvider.System);
        PlaySoundAction action = new(
            clips,
            new SoundClipOverlayNotifierAdapter(widgets, lane, _channels),
            lane,
            _channels
        );

        ActionResult result = await action.ExecuteAsync(
            new()
            {
                BroadcasterId = Channel,
                TriggeredByUserId = "viewer-9",
                TriggeredByDisplayName = "viewer",
                MessageId = "m1",
                RawMessage = "!crash",
                CancellationToken = default,
            },
            new()
            {
                Type = "play_sound",
                Parameters = new Dictionary<string, JsonElement>
                {
                    ["clip"] = JsonSerializer.SerializeToElement("crash"),
                    ["synced"] = JsonSerializer.SerializeToElement(true),
                },
            }
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        PlaySoundPayload sent = widgets
            .ReceivedCalls()
            .SelectMany(call => call.GetArguments())
            .OfType<PlaySoundPayload>()
            .Single();
        sent.Synced.Should().BeTrue();
        sent.PlaybackUrl.Should().Be("/crash.mp3");
    }

    // Live 2026-12-10: the raid sound plays in the overlay's lane, so a TTS line after it must wait for it.
    [Theory]
    [InlineData(null, false, 3000)]
    [InlineData("x", false, 0)]
    [InlineData(null, true, 0)]
    public async Task Only_a_clip_with_no_handle_that_is_not_synced_holds_the_audio_lane(
        string? handle,
        bool synced,
        int laneMs
    )
    {
        OverlayAudioLane lane = new(new FakeTimeProvider());
        SoundClipOverlayNotifierAdapter adapter = new(
            Substitute.For<IWidgetNotifier>(),
            lane,
            _channels
        );

        await adapter.PlaySoundAsync(
            Channel,
            new SoundPlaybackDto(Guid.NewGuid(), "/raid.mp3", 80, 3000, handle, synced)
        );

        lane.RemainingMs(Channel).Should().Be(laneMs);
    }

    [Fact]
    public async Task A_sound_from_a_linked_chat_plays_and_stops_on_the_audio_page_of_the_main_channel()
    {
        LinkKickToChannel();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        OverlayAudioLane lane = new(new FakeTimeProvider());
        SoundClipOverlayNotifierAdapter adapter = new(widgets, lane, _channels);

        await adapter.PlaySoundAsync(Kick, new(Guid.NewGuid(), "/raid.mp3", 80, 3000));
        await adapter.StopSoundAsync(Kick, handle: null, all: true);

        lane.RemainingMs(Channel).Should().Be(3000);
        lane.RemainingMs(Kick).Should().Be(0);
        await widgets
            .Received(1)
            .PlaySoundAsync(
                Channel.ToString(),
                Arg.Is<PlaySoundPayload>(sent => sent.PlaybackUrl == "/raid.mp3"),
                Arg.Any<CancellationToken>()
            );
        await widgets
            .Received(1)
            .StopSoundAsync(
                Channel.ToString(),
                Arg.Is<StopSoundPayload>(sent => sent.All),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_lockdown_of_the_chat_or_of_the_main_channel_keeps_the_sound_quiet(
        bool onLinkedChat
    )
    {
        LinkKickToChannel();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        widgets
            .IsSilencedAsync(
                onLinkedChat ? Kick : Channel,
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(true);
        OverlayAudioLane lane = new(new FakeTimeProvider());

        await new SoundClipOverlayNotifierAdapter(widgets, lane, _channels).PlaySoundAsync(
            Kick,
            new(Guid.NewGuid(), "/raid.mp3", 80, 3000)
        );

        lane.RemainingMs(Channel).Should().Be(0);
        widgets
            .ReceivedCalls()
            .SelectMany(call => call.GetArguments())
            .OfType<PlaySoundPayload>()
            .Should()
            .BeEmpty();
    }

    [Fact]
    public async Task Speech_from_a_linked_chat_plays_on_the_tts_page_of_the_main_channel()
    {
        LinkKickToChannel();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        OverlayAudioLane lane = new(new FakeTimeProvider());

        await new SoundClipOverlayNotifierAdapter(widgets, lane, _channels).PlayTtsAsync(
            Kick,
            new(Guid.Empty, "/speech.mp3", 80, 3000)
        );

        lane.RemainingMs(Channel).Should().Be(3000);
        lane.RemainingMs(Kick).Should().Be(0);
        await widgets
            .Received(1)
            .PlayTtsClipAsync(
                Channel.ToString(),
                Arg.Is<PlaySoundPayload>(sent => sent.PlaybackUrl == "/speech.mp3"),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_lockdown_of_the_chat_or_of_the_main_channel_keeps_the_speech_quiet(
        bool onLinkedChat
    )
    {
        LinkKickToChannel();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        widgets
            .IsSilencedAsync(
                onLinkedChat ? Kick : Channel,
                "tts_speak",
                Arg.Any<CancellationToken>()
            )
            .Returns(true);
        OverlayAudioLane lane = new(new FakeTimeProvider());

        await new SoundClipOverlayNotifierAdapter(widgets, lane, _channels).PlayTtsAsync(
            Kick,
            new(Guid.Empty, "/speech.mp3", 80, 3000)
        );

        lane.RemainingMs(Channel).Should().Be(0);
        widgets
            .ReceivedCalls()
            .SelectMany(call => call.GetArguments())
            .OfType<PlaySoundPayload>()
            .Should()
            .BeEmpty();
    }

    private void LinkKickToChannel() =>
        _channels
            .Get(Kick)
            .Returns(
                new ChannelContext
                {
                    BroadcasterId = Kick,
                    TwitchChannelId = "kick-1",
                    ChannelName = "kick_channel",
                    ConfigBroadcasterId = Channel,
                }
            );
}
