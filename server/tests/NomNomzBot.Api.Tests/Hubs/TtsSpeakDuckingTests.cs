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
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Infrastructure.Sound;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>A spoken TTS line ducks the channel's music by the stored percent, for as long as the line lasts (S-PD-8b).</summary>
public sealed class TtsSpeakDuckingTests
{
    private static readonly Guid Channel = Guid.Parse("019f3000-1111-7000-8000-000000000001");

    private static Task<IMusicDuckScheduler> SpeakAsync(
        int duckPercent,
        int durationMs,
        string? audioUrl
    ) =>
        SpeakAsync(duckPercent, durationMs, audioUrl, new OverlayAudioLane(new FakeTimeProvider()));

    private static async Task<IMusicDuckScheduler> SpeakAsync(
        int duckPercent,
        int durationMs,
        string? audioUrl,
        IOverlayAudioLane lane,
        ILockdownService? lockdown = null
    )
    {
        IChannelAudioMixService mix = Substitute.For<IChannelAudioMixService>();
        mix.GetAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(Result.Success(new ChannelAudioMixDto(100, 100, duckPercent)));
        IMusicDuckScheduler ducks = Substitute.For<IMusicDuckScheduler>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        TtsSpeakBroadcastHandler handler = new(
            db,
            Substitute.For<IWidgetNotifier>(),
            Substitute.For<IOverlayPresenceRegistry>(),
            mix,
            ducks,
            lane,
            NullLogger<TtsSpeakBroadcastHandler>.Instance,
            lockdown
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = Channel,
                Text = "hello",
                VoiceId = "voice-1",
                Provider = "edge",
                CharacterCount = 5,
                DurationMs = durationMs,
                RequestedByTwitchUserId = "42",
                DispatchMode = "self_host",
                AudioUrl = audioUrl,
            }
        );
        return ducks;
    }

    [Fact]
    public async Task A_server_audio_line_ducks_the_music_by_the_stored_percent_for_its_duration()
    {
        IMusicDuckScheduler ducks = await SpeakAsync(35, 4200, "data:audio/mpeg;base64,AAAA");

        await ducks.Received(1).DuckAsync(Channel, 35, 4200, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_client_edge_line_ducks_the_music_too()
    {
        IMusicDuckScheduler ducks = await SpeakAsync(50, 1500, audioUrl: null);

        await ducks.Received(1).DuckAsync(Channel, 50, 1500, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_line_dropped_by_a_lockdown_leaves_the_music_and_the_audio_lane_alone()
    {
        ILockdownService lockdown = Substitute.For<ILockdownService>();
        lockdown
            .IsOutputSilencedAsync(Channel, LockdownOutput.Tts, Arg.Any<CancellationToken>())
            .Returns(true);
        OverlayAudioLane lane = new(new FakeTimeProvider());

        IMusicDuckScheduler ducks = await SpeakAsync(
            35,
            4200,
            "data:audio/mpeg;base64,AAAA",
            lane,
            lockdown
        );

        ducks.ReceivedCalls().Should().BeEmpty();
        lane.Enqueue(Channel, 1000).Should().Be(1000, "no dropped line holds the lane");
    }

    // Live 2026-12-10: a raid sound played first, then the line; the music came back while the line still spoke.
    [Fact]
    public async Task A_line_queued_behind_a_sound_keeps_the_music_down_until_the_line_ends()
    {
        OverlayAudioLane lane = new(new FakeTimeProvider());
        lane.Enqueue(Channel, 3000);

        IMusicDuckScheduler ducks = await SpeakAsync(35, 4200, "data:audio/mpeg;base64,AAAA", lane);

        await ducks.Received(1).DuckAsync(Channel, 35, 7200, Arg.Any<CancellationToken>());
    }
}
