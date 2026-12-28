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

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Eventing;

namespace NomNomzBot.Infrastructure.Music.Playback;

/// <summary>
/// Gives each channel one <see cref="PlaybackDirector"/> over its live song request queue and the real
/// engines of <see cref="IPlaybackEngineFactory"/>, and passes every input to it. The director is the only
/// thing that removes a row from that queue or sends an engine command. The registry keeps the engines it
/// built, so a poll result can be given to the engine that learns by polling.
/// </summary>
public sealed class PlaybackDirectorRegistry(
    ISongRequestQueueStore queueStore,
    IPlaybackEngineFactory engines,
    IEventBus bus,
    TimeProvider time,
    IOutboundSanctionAccessor? sanctions = null,
    IActiveInstanceGate? instanceGate = null,
    ILogger<PlaybackDirectorRegistry>? logger = null,
    IHeldSpotifyStore? heldSpotify = null,
    IYouTubeOffSwitch? youTubeOff = null,
    IOwnerVolumeStore? volumeStore = null,
    IChannelRegistry? channelRegistry = null,
    DetachedWork? detachedWork = null
)
    : IPlaybackInputSink,
        IPlaybackStateReader,
        IPlaybackReportSink,
        IEngineFeed,
        IPlaybackRequesterEraser,
        IDisposable
{
    private readonly ConcurrentDictionary<Guid, Lazy<ChannelPlayback>> _channels = new();

    // The bot's own instance, whose stop waits for a running check; a registry built by hand keeps its own.
    private readonly DetachedWork _detachedWork =
        detachedWork ?? new(NullLogger<DetachedWork>.Instance);

    /// <summary>Reaches every director that exists, on a standby instance too; it never creates one.</summary>
    public async Task ForgetRequesterAsync(Guid personId, CancellationToken ct = default)
    {
        foreach (Lazy<ChannelPlayback> channel in _channels.Values)
            await channel.Value.Director.HandleAsync(new RequesterErased(personId), ct);
    }

    /// <summary>
    /// Blue/green overlap: a standby instance never starts music on its own. A waiting request
    /// (<see cref="RequestAdded"/>) and a player page attaching (<see cref="OutputAttached"/>) are the two inputs
    /// that make an idle director start the head, so only the active instance acts on them. An old instance
    /// losing its pages at a switchover (<see cref="OutputDetached"/>) must not act either. Every other input
    /// (owner controls, reports) still reaches the director on any instance.
    /// <para>
    /// A linked channel (Kick, YouTube) has no director of its own: its input goes to the main channel. Its
    /// overlay page is not the player of the main channel, so that page coming or going is ignored.
    /// </para>
    /// </summary>
    public Task<PlaybackInputOutcome> SendAsync(
        Guid broadcasterId,
        PlaybackInput input,
        CancellationToken ct = default
    )
    {
        Guid main = MainChannelOf(broadcasterId);
        bool isPageInput = input is OutputAttached or OutputDetached;
        bool isStandby = instanceGate is { IsActiveInstance: false };
        if (isStandby && (isPageInput || input is RequestAdded))
            return Task.FromResult(PlaybackInputOutcome.Ignored);
        if (isPageInput && main != broadcasterId)
            return Task.FromResult(PlaybackInputOutcome.Ignored);

        return ChannelOf(main).Director.HandleAsync(input, ct);
    }

    private Guid MainChannelOf(Guid channelId) =>
        channelRegistry?.Get(channelId)?.ConfigBroadcasterId ?? channelId;

    public PlaybackState StateOf(Guid channelId) =>
        _channels.TryGetValue(MainChannelOf(channelId), out Lazy<ChannelPlayback>? channel) switch
        {
            true => channel.Value.Director.State,
            false => PlaybackState.Idle,
        };

    public PlaybackLevel LevelOf(Guid channelId) =>
        _channels.TryGetValue(MainChannelOf(channelId), out Lazy<ChannelPlayback>? channel) switch
        {
            true => channel.Value.Director.Level,
            false => PlaybackLevel.Default,
        };

    public string? BlockedReasonOf(Guid channelId) =>
        _channels.TryGetValue(MainChannelOf(channelId), out Lazy<ChannelPlayback>? channel) switch
        {
            true => channel.Value.Director.BlockedReason,
            false => null,
        };

    public Task ReportAsync(
        Guid broadcasterId,
        EngineSignal signal,
        CancellationToken ct = default
    ) => SendAsync(broadcasterId, signal, ct);

    /// <summary>
    /// Gives the poll to the channel's polled engine. A channel that has no director yet, or has no polled
    /// engine, is left alone: a poll alone never creates playback state.
    /// </summary>
    public async Task ObservePollAsync(
        Guid broadcasterId,
        TrackInfo? polled,
        CancellationToken ct = default
    )
    {
        if (!_channels.TryGetValue(broadcasterId, out Lazy<ChannelPlayback>? channel))
            return;

        foreach (
            IPolledPlaybackEngine engine in channel.Value.Engines.OfType<IPolledPlaybackEngine>()
        )
            await engine.ObserveAsync(polled);
    }

    /// <summary>
    /// Gives the player report to the channel's player-reporting engine. A channel that has no director yet,
    /// or has no such engine, is left alone: a report alone never creates playback state.
    /// </summary>
    public async Task<bool> ReportPlayerAsync(
        Guid broadcasterId,
        YouTubePlayerReport report,
        CancellationToken ct = default
    )
    {
        if (!_channels.TryGetValue(broadcasterId, out Lazy<ChannelPlayback>? channel))
            return false;

        bool taken = false;
        foreach (
            IPlayerReportingEngine engine in channel.Value.Engines.OfType<IPlayerReportingEngine>()
        )
        {
            await engine.ReportAsync(report);
            taken = true;
        }

        return taken;
    }

    public void Dispose()
    {
        foreach (Lazy<ChannelPlayback> channel in _channels.Values)
            if (channel.IsValueCreated)
            {
                channel.Value.DeadlineTimer.Dispose();
                channel.Value.Director.Dispose();
            }
    }

    private ChannelPlayback ChannelOf(Guid broadcasterId) =>
        _channels.GetOrAdd(broadcasterId, id => new(() => Create(id))).Value;

    private ChannelPlayback Create(Guid broadcasterId)
    {
        IReadOnlyList<IPlaybackEngine> built = engines.Create(broadcasterId);

        PlaybackDirector director = new(
            broadcasterId,
            built,
            new SongRequestPlaybackQueue(queueStore.GetOrCreate(broadcasterId.ToString())),
            time,
            bus,
            sanctions,
            heldSpotify,
            youTubeOff,
            volumeStore
        );

        return new(
            director,
            built,
            new PlaybackDeadlineTimer(
                broadcasterId,
                director,
                time,
                instanceGate,
                _detachedWork,
                logger
            )
        );
    }

    private sealed record ChannelPlayback(
        PlaybackDirector Director,
        IReadOnlyList<IPlaybackEngine> Engines,
        PlaybackDeadlineTimer DeadlineTimer
    );
}
