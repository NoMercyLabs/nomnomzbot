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

using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Api.Hubs;

/// <summary>
/// Adapts the Application-layer <see cref="ISoundClipOverlayNotifier"/> abstraction to the
/// <see cref="IWidgetNotifier"/> SignalR hub — bridges the Infrastructure→API dependency boundary so
/// <c>SoundClipService</c> never takes a direct reference to the SignalR layer. A sound or
/// a spoken clip from a linked Kick or YouTube chat goes to the page of the main channel, the one the streamer
/// has in OBS.
/// </summary>
internal sealed class SoundClipOverlayNotifierAdapter : ISoundClipOverlayNotifier
{
    private const string SoundEvent = "play_sound";
    private const string SpeechEvent = "tts_speak";

    private readonly IWidgetNotifier _notifier;
    private readonly IOverlayAudioLane _lane;
    private readonly IChannelRegistry _channels;

    public SoundClipOverlayNotifierAdapter(
        IWidgetNotifier notifier,
        IOverlayAudioLane lane,
        IChannelRegistry channels
    )
    {
        _notifier = notifier;
        _lane = lane;
        _channels = channels;
    }

    private Guid PageOwner(Guid broadcasterId) =>
        _channels.Get(broadcasterId)?.ConfigBroadcasterId ?? broadcasterId;

    public async Task PlaySoundAsync(
        Guid broadcasterId,
        SoundPlaybackDto playback,
        CancellationToken ct = default
    )
    {
        // A sound a lockdown drops must not take a place in the lane: later lines would wait for nothing.
        Guid page = PageOwner(broadcasterId);
        if (await IsSilencedAsync(broadcasterId, page, SoundEvent, ct))
            return;

        JoinLane(page, playback);
        await _notifier.PlaySoundAsync(
            page.ToString(),
            new(playback.PlaybackUrl, playback.Volume, playback.Handle, playback.Synced),
            ct
        );
    }

    public async Task PlayTtsAsync(
        Guid broadcasterId,
        SoundPlaybackDto playback,
        CancellationToken ct = default
    )
    {
        Guid page = PageOwner(broadcasterId);
        if (await IsSilencedAsync(broadcasterId, page, SpeechEvent, ct))
            return;

        JoinLane(page, playback);
        await _notifier.PlayTtsClipAsync(
            page.ToString(),
            new(playback.PlaybackUrl, playback.Volume, playback.Handle, playback.Synced),
            ct
        );
    }

    // A lockdown of the chat it came from or of the channel that owns the page keeps it quiet.
    private async Task<bool> IsSilencedAsync(
        Guid chat,
        Guid page,
        string widgetEvent,
        CancellationToken ct
    ) =>
        await _notifier.IsSilencedAsync(chat, widgetEvent, ct)
        || (page != chat && await _notifier.IsSilencedAsync(page, widgetEvent, ct));

    // The overlay plays a clip with no handle that is not synced in its one audio lane, in place of the clip
    // that is playing there now.
    private void JoinLane(Guid broadcasterId, SoundPlaybackDto playback)
    {
        if (playback.Handle is null && !playback.Synced)
            _lane.EnqueueClip(broadcasterId, playback.DurationMs);
    }

    public Task StopSoundAsync(
        Guid broadcasterId,
        string? handle,
        bool all,
        CancellationToken ct = default
    ) => _notifier.StopSoundAsync(PageOwner(broadcasterId).ToString(), new(handle, all), ct);
}
