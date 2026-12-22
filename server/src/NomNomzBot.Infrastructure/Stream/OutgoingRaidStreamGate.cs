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

using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Raids;
using NomNomzBot.Infrastructure.Stream.PipelineActions;

namespace NomNomzBot.Infrastructure.Stream;

/// <summary>
/// In-memory raid state per channel for <see cref="IOutgoingRaidStreamGate"/>. A raid record lives for
/// Twitch's raid window from its start (pending) or from its commit (committed); after that it is forgotten
/// and a stop runs at once again. Lost on restart on purpose: a held stop never outlives the process.
/// </summary>
public sealed class OutgoingRaidStreamGate(
    TimeProvider clock,
    ILogger<OutgoingRaidStreamGate> logger
) : IOutgoingRaidStreamGate, IDisposable
{
    private static readonly TimeSpan RaidWindow = TimeSpan.FromSeconds(
        StartRaidAction.TwitchRaidWindowSeconds
    );

    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, OutgoingRaid> _raids = [];

    public void RaidStarted(Guid broadcasterId)
    {
        lock (_lock)
        {
            // start_raid and channel.moderate both report one raid; the first report keeps its start time.
            if (_raids.TryGetValue(broadcasterId, out OutgoingRaid? known) && IsPending(known))
                return;

            Forget(broadcasterId);
            _raids[broadcasterId] = new(clock.GetUtcNow());
        }
    }

    public void RaidCancelled(Guid broadcasterId)
    {
        lock (_lock)
        {
            if (!_raids.TryGetValue(broadcasterId, out OutgoingRaid? raid) || !IsPending(raid))
                return;

            Forget(broadcasterId);
            if (raid.StopHeld)
                logger.LogInformation(
                    "The raid of {BroadcasterId} was cancelled before Twitch committed it; the held stream stop is dropped and the stream keeps running",
                    broadcasterId
                );
        }
    }

    public bool RaidCommitted(Guid broadcasterId)
    {
        lock (_lock)
        {
            if (!_raids.TryGetValue(broadcasterId, out OutgoingRaid? raid) || !IsPending(raid))
            {
                Forget(broadcasterId);
                _raids[broadcasterId] = new(clock.GetUtcNow()) { CommittedAt = clock.GetUtcNow() };
                return false;
            }

            raid.Expiry?.Dispose();
            raid.CommittedAt = clock.GetUtcNow();
            bool stopOwed = raid.StopHeld;
            raid.StopHeld = false;
            return stopOwed;
        }
    }

    public StreamStopDecision RequestStreamStop(Guid broadcasterId)
    {
        lock (_lock)
        {
            if (!_raids.TryGetValue(broadcasterId, out OutgoingRaid? raid) || IsOver(raid))
            {
                Forget(broadcasterId);
                return StreamStopDecision.StopNow;
            }

            if (raid.CommittedAt is not null)
                return raid.StreamStopped switch
                {
                    true => StreamStopDecision.AlreadyStopped,
                    false => StreamStopDecision.StopNow,
                };

            HoldStop(broadcasterId, raid);
            return StreamStopDecision.Held;
        }
    }

    public void StreamStopped(Guid broadcasterId)
    {
        lock (_lock)
        {
            if (
                _raids.TryGetValue(broadcasterId, out OutgoingRaid? raid)
                && raid.CommittedAt is not null
            )
                raid.StreamStopped = true;
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            foreach (OutgoingRaid raid in _raids.Values)
                raid.Expiry?.Dispose();
            _raids.Clear();
        }
    }

    private void HoldStop(Guid broadcasterId, OutgoingRaid raid)
    {
        raid.StopHeld = true;
        if (raid.Expiry is not null)
            return;

        TimeSpan untilWindowEnds = raid.StartedAt + RaidWindow - clock.GetUtcNow();
        raid.Expiry = clock.CreateTimer(
            _ => DropUncommittedStop(broadcasterId, raid),
            state: null,
            untilWindowEnds,
            Timeout.InfiniteTimeSpan
        );
        logger.LogInformation(
            "A stream stop for {BroadcasterId} is held until Twitch commits the raid (at most {WindowSeconds}s after the raid started)",
            broadcasterId,
            RaidWindow.TotalSeconds
        );
    }

    private void DropUncommittedStop(Guid broadcasterId, OutgoingRaid raid)
    {
        lock (_lock)
        {
            bool stillWaiting =
                _raids.TryGetValue(broadcasterId, out OutgoingRaid? current)
                && current == raid
                && raid.CommittedAt is null;
            if (!stillWaiting)
                return;

            Forget(broadcasterId);
            if (raid.StopHeld)
                logger.LogInformation(
                    "Twitch did not commit the raid of {BroadcasterId} inside the {WindowSeconds}s raid window; the held stream stop is dropped and the stream keeps running",
                    broadcasterId,
                    RaidWindow.TotalSeconds
                );
        }
    }

    private bool IsPending(OutgoingRaid raid) => raid.CommittedAt is null && !IsOver(raid);

    private bool IsOver(OutgoingRaid raid) =>
        clock.GetUtcNow() - (raid.CommittedAt ?? raid.StartedAt) >= RaidWindow;

    private void Forget(Guid broadcasterId)
    {
        if (_raids.Remove(broadcasterId, out OutgoingRaid? raid))
            raid.Expiry?.Dispose();
    }

    private sealed class OutgoingRaid(DateTimeOffset startedAt)
    {
        public DateTimeOffset StartedAt { get; } = startedAt;

        public DateTimeOffset? CommittedAt { get; set; }

        public bool StopHeld { get; set; }

        public bool StreamStopped { get; set; }

        public ITimer? Expiry { get; set; }
    }
}
