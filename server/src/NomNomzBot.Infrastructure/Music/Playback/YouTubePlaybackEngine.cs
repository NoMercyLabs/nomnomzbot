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

using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Music.ValueObjects;

namespace NomNomzBot.Infrastructure.Music.Playback;

/// <summary>
/// The YouTube engine of one channel, over the existing provider and the overlay player's dispatcher
/// (music-playback-determinism.md section 11.2). Start is <c>PlayNowAsync</c>; Stop is <c>youtube.stop</c>;
/// Previous is not here (seek to 0 and start the item again); the queue and the hand-over are never used.
/// The overlay player pushes its state, so <see cref="ReportAsync"/> relays each report. Shuffle, repeat,
/// devices, transfer and the embedded token do not exist on this engine and answer NotSupported.
/// </summary>
public sealed class YouTubePlaybackEngine(
    Guid broadcasterId,
    Func<EngineLease> open,
    IYouTubePlayerStateStore store
) : IPlayerReportingEngine, IPlaybackEngineProviderControls
{
    private readonly EngineSignalRelay _relay = new();
    private string? _startedUri;

    public EngineKind Kind => EngineKind.YouTube;

    public MusicProviderCapabilities Capabilities
    {
        get
        {
            using EngineLease lease = open();

            return lease.Provider.Capabilities;
        }
    }

    public event Func<EngineSignal, Task> Reports
    {
        add => _relay.Signals += value;
        remove => _relay.Signals -= value;
    }

    public async Task<EngineStartResult> StartAsync(
        PlaybackItem item,
        CancellationToken ct = default
    )
    {
        await using EngineLease lease = open();
        EngineStartResult result = await GuardFor(lease)
            .StartAsync(
                () => lease.PlayNow.PlayNowAsync(broadcasterId, item.Uri, ct),
                "YouTube could not play the video.",
                ct
            );
        if (result.Accepted)
            _startedUri = item.Uri;

        return result;
    }

    public Task PauseAsync(CancellationToken ct = default) =>
        CommandAsync(lease => lease.Provider.PauseAsync(broadcasterId, ct), ct);

    public Task ResumeAsync(CancellationToken ct = default) =>
        CommandAsync(lease => lease.Provider.PlayAsync(broadcasterId, ct), ct);

    public Task StopAsync(CancellationToken ct = default) =>
        CommandAsync(lease => lease.Dispatcher.StopAsync(broadcasterId, ct), ct);

    /// <summary>True when a Music Player page is open to play the video.</summary>
    public async Task<bool> CanStartAsync(CancellationToken ct = default)
    {
        await using EngineLease lease = open();

        return await GuardFor(lease).IsReadyAsync(ct);
    }

    /// <summary>A page that reloaded mid-video gets that video back; open players are found by the replay.</summary>
    public async Task ReattachOutputAsync(bool pageIsPlaying, CancellationToken ct = default)
    {
        await using EngineLease lease = open();
        await lease.Dispatcher.ReplayCurrentAsync(broadcasterId, pageIsPlaying, ct);
    }

    /// <summary>The overlay player takes whole seconds. A position in a trimmed video counts from its music start.</summary>
    public Task SeekAsync(int positionMs, CancellationToken ct = default)
    {
        int startMs =
            _startedUri is not null && YouTubeVideoId.Extract(_startedUri) is { } videoId
                ? store.PushedTrack(broadcasterId, videoId)?.StartMs ?? 0
                : 0;

        return CommandAsync(
            lease => lease.Provider.SeekAsync(broadcasterId, (positionMs + startMs) / 1000, ct),
            ct
        );
    }

    public Task SetVolumeAsync(int level, CancellationToken ct = default) =>
        CommandAsync(lease => lease.Provider.SetVolumeAsync(broadcasterId, level, ct), ct);

    /// <summary>The overlay player ramps its own volume, so one call is enough.</summary>
    public bool CanCrossfade => true;

    public Task FadeVolumeAsync(int toLevel, int durationMs, CancellationToken ct = default) =>
        CommandAsync(
            async lease =>
                await lease.Dispatcher.FadeVolumeAsync(
                    broadcasterId,
                    await lease.Dispatcher.FindPlayersAsync(broadcasterId, ct),
                    toLevel,
                    durationMs,
                    ct
                ),
            ct
        );

    public Task<EngineControlResult> SetShuffleAsync(
        bool enabled,
        CancellationToken ct = default
    ) => Task.FromResult(EngineControlResult.NotSupported);

    public Task<EngineControlResult> SetRepeatAsync(
        MusicRepeatMode mode,
        CancellationToken ct = default
    ) => Task.FromResult(EngineControlResult.NotSupported);

    public Task<EngineControlResult<IReadOnlyList<MusicDeviceInfo>>> GetDevicesAsync(
        CancellationToken ct = default
    ) => Task.FromResult(EngineControlResult<IReadOnlyList<MusicDeviceInfo>>.NotSupported);

    public Task<EngineControlResult> TransferAsync(
        string deviceId,
        bool play,
        CancellationToken ct = default
    ) => Task.FromResult(EngineControlResult.NotSupported);

    public Task<EngineControlResult<string>> GetEmbeddedTokenAsync(
        CancellationToken ct = default
    ) => Task.FromResult(EngineControlResult<string>.NotSupported);

    /// <summary>
    /// Relays one report from the overlay player. A video that ended or errored relays only
    /// <see cref="TrackEnded"/>, as the report service already treats both as the end.
    /// </summary>
    public async Task ReportAsync(YouTubePlayerReport report)
    {
        string uri = UriFor(report.VideoId);

        // An ended or failed video is the end of the track, not a pause: a failure at 30 s would read as an
        // owner pause and the director would then ignore the end.
        if (report.State is YouTubePlayerState.Ended or YouTubePlayerState.Error)
        {
            await _relay.RaiseAsync(new TrackEnded(EngineKind.YouTube, uri));
            return;
        }

        if (report.State == YouTubePlayerState.Ending)
        {
            await _relay.RaiseAsync(new TrackEnding(EngineKind.YouTube, uri));
            return;
        }

        // The director reads progress and length of the music section: the next hand-over follows its end.
        YouTubeQueuedTrack? known = store.PushedTrack(broadcasterId, report.VideoId);

        await _relay.RaiseAsync(
            new EngineReport(
                EngineKind.YouTube,
                uri,
                report.State == YouTubePlayerState.Playing,
                known?.ProgressOf(report.PositionMs) ?? (int)report.PositionMs,
                known?.PlayedDurationMs ?? 0
            )
        );
    }

    private async Task CommandAsync(Func<EngineLease, Task> command, CancellationToken ct)
    {
        await using EngineLease lease = open();

        await GuardFor(lease).CommandAsync(() => command(lease), ct);
    }

    private EngineCommandGuard GuardFor(EngineLease lease) =>
        new(
            EngineKind.YouTube,
            async ct =>
                (await lease.PlayerGate.HasPlayerAsync(broadcasterId, ct)) switch
                {
                    true => null,
                    false => EngineBlockReason.NoOutput,
                }
        );

    /// <summary>
    /// The uri the item was started with when it is this video, so the director matches the item. A video
    /// this engine did not start (the legacy hand-over pushed it) is named by the watch url a queue row carries.
    /// </summary>
    private string UriFor(string videoId) =>
        (_startedUri is not null && YouTubeVideoId.Extract(_startedUri) == videoId) switch
        {
            true => _startedUri,
            false => YouTubeMusicProvider.WatchUrl(videoId),
        };
}
