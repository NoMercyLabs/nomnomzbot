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
/// Twitch's raid window from its start (pending) or from its commit (committed); after that, or once it is
/// cancelled, it is over and a stop runs at once again. Lost on restart on purpose: a held stop never outlives
/// the process.
/// </summary>
public sealed class OutgoingRaidStreamGate(
    TimeProvider clock,
    ILogger<OutgoingRaidStreamGate> logger
) : IOutgoingRaidStreamGate, IDisposable
{
    private static readonly TimeSpan RaidWindow = TimeSpan.FromSeconds(
        StartRaidAction.TwitchRaidWindowSeconds
    );

    /// <summary>
    /// The countdown Twitch documents and shows (https://dev.twitch.tv/docs/api/raids/). <see cref="RaidWindow"/>
    /// is longer on purpose: it is how long the bot still waits for a late raid.
    /// </summary>
    private static readonly TimeSpan Countdown = TimeSpan.FromSeconds(90);

    /// <summary>How long the end of a raid stays readable for the dashboard.</summary>
    private static readonly TimeSpan EndShown = TimeSpan.FromSeconds(10);

    /// <summary>How long a cancelled raid stays known to the run that started it: longer than any run waits.</summary>
    private static readonly TimeSpan CancelKept = TimeSpan.FromHours(1);

    /// <summary>How late Twitch's own report of a cancel can come after the bot recorded that cancel.</summary>
    private static readonly TimeSpan CancelReportDelay = TimeSpan.FromSeconds(10);

    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, OutgoingRaid> _raids = [];
    private readonly List<(Guid BroadcasterId, OutgoingRaid Raid)> _cancelled = [];

    public DateTimeOffset RaidStarted(Guid broadcasterId, OutgoingRaidTarget target)
    {
        lock (_lock)
        {
            if (_raids.TryGetValue(broadcasterId, out OutgoingRaid? known) && IsPending(known))
            {
                // start_raid and channel.moderate both report one raid; the first report keeps its start time.
                if (known.Target.UserId == target.UserId)
                {
                    known.Target = target with { Viewers = target.Viewers ?? known.Target.Viewers };
                    return known.StartedAt;
                }

                // start_raid also reports success while another raid is in flight. Only a report with a viewer
                // count comes from Twitch, so only that one can name another raid.
                if (target.Viewers is null)
                    return known.StartedAt;
            }

            Forget(broadcasterId);
            OutgoingRaid started = new(clock.GetUtcNow(), target);
            _raids[broadcasterId] = started;
            return started.StartedAt;
        }
    }

    public void RaidCancelled(Guid broadcasterId, string? targetUserId = null)
    {
        lock (_lock)
        {
            if (!_raids.TryGetValue(broadcasterId, out OutgoingRaid? raid) || !IsPending(raid))
                return;

            DateTimeOffset now = clock.GetUtcNow();
            if (
                raid.Target.UserId != targetUserId
                && IsLateCancelReport(broadcasterId, targetUserId, now)
            )
                return;

            raid.Expiry?.Dispose();
            raid.CancelledAt = now;
            _cancelled.RemoveAll(ended => now - ended.Raid.CancelledAt >= CancelKept);
            _cancelled.Add((broadcasterId, raid));
            raid.Cancellation.TrySetResult();
            if (raid.StopHeld)
                logger.LogInformation(
                    "The raid of {BroadcasterId} was cancelled before Twitch committed it; the held stream stop is dropped and the stream keeps running",
                    broadcasterId
                );
        }
    }

    public bool IsCancelled(Guid broadcasterId, DateTimeOffset raidStartedAt)
    {
        lock (_lock)
            return Find(broadcasterId, raidStartedAt)?.CancelledAt is not null;
    }

    public async Task<bool> WaitUnlessCancelledAsync(
        Guid broadcasterId,
        DateTimeOffset raidStartedAt,
        TimeSpan duration,
        CancellationToken ct = default
    )
    {
        OutgoingRaid? raid;
        lock (_lock)
            raid = Find(broadcasterId, raidStartedAt);

        // A raid that ended without a cancel can no longer be cancelled: only the time is left to wait for.
        if (raid is null)
        {
            await Task.Delay(duration, clock, ct);
            return true;
        }

        try
        {
            await raid.Cancellation.Task.WaitAsync(duration, clock, ct);
            return false;
        }
        catch (TimeoutException)
        {
            return true;
        }
    }

    public bool RaidCommitted(Guid broadcasterId, OutgoingRaidTarget target)
    {
        lock (_lock)
        {
            if (!_raids.TryGetValue(broadcasterId, out OutgoingRaid? raid) || !IsPending(raid))
            {
                Forget(broadcasterId);
                _raids[broadcasterId] = new(clock.GetUtcNow(), target)
                {
                    CommittedAt = clock.GetUtcNow(),
                };
                return false;
            }

            raid.Expiry?.Dispose();
            raid.Target = target;
            raid.CommittedAt = clock.GetUtcNow();
            bool stopOwed = raid.StopHeld;
            raid.StopHeld = false;
            return stopOwed;
        }
    }

    public OutgoingRaidState? Current(Guid broadcasterId)
    {
        lock (_lock)
        {
            if (!_raids.TryGetValue(broadcasterId, out OutgoingRaid? raid))
                return null;

            OutgoingRaidState state = raid switch
            {
                { CancelledAt: { } cancelledAt } => State(
                    raid,
                    OutgoingRaidStatus.Cancelled,
                    cancelledAt + EndShown
                ),
                { CommittedAt: { } committedAt } => State(
                    raid,
                    OutgoingRaidStatus.Gone,
                    committedAt + EndShown
                ),
                _ => State(raid, OutgoingRaidStatus.Started, raid.StartedAt + RaidWindow),
            };
            return clock.GetUtcNow() < state.ShowUntil ? state : null;
        }
    }

    public StreamStopDecision RequestStreamStop(Guid broadcasterId)
    {
        lock (_lock)
        {
            // An ended raid stays on record: the dashboard still shows for a moment how it ended.
            if (!_raids.TryGetValue(broadcasterId, out OutgoingRaid? raid) || IsOver(raid))
                return StreamStopDecision.StopNow;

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
                && raid.CommittedAt is null
                && raid.CancelledAt is null;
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

    private OutgoingRaid? Find(Guid broadcasterId, DateTimeOffset startedAt)
    {
        if (
            _raids.TryGetValue(broadcasterId, out OutgoingRaid? current)
            && current.StartedAt == startedAt
        )
            return current;

        return _cancelled
            .Find(ended =>
                ended.BroadcasterId == broadcasterId && ended.Raid.StartedAt == startedAt
            )
            .Raid;
    }

    private bool IsLateCancelReport(Guid broadcasterId, string? targetUserId, DateTimeOffset now) =>
        _cancelled.Exists(ended =>
            ended.BroadcasterId == broadcasterId
            && ended.Raid.Target.UserId == targetUserId
            && now - ended.Raid.CancelledAt < CancelReportDelay
        );

    private bool IsPending(OutgoingRaid raid) => raid.CommittedAt is null && !IsOver(raid);

    private bool IsOver(OutgoingRaid raid) =>
        raid.CancelledAt is not null
        || clock.GetUtcNow() - (raid.CommittedAt ?? raid.StartedAt) >= RaidWindow;

    private static OutgoingRaidState State(
        OutgoingRaid raid,
        OutgoingRaidStatus status,
        DateTimeOffset showUntil
    ) => new(status, raid.Target, raid.StartedAt, raid.StartedAt + Countdown, showUntil);

    private void Forget(Guid broadcasterId)
    {
        if (_raids.Remove(broadcasterId, out OutgoingRaid? raid))
            raid.Expiry?.Dispose();
    }

    private sealed class OutgoingRaid(DateTimeOffset startedAt, OutgoingRaidTarget target)
    {
        public DateTimeOffset StartedAt { get; } = startedAt;

        public OutgoingRaidTarget Target { get; set; } = target;

        public DateTimeOffset? CommittedAt { get; set; }

        public DateTimeOffset? CancelledAt { get; set; }

        /// <summary>Completes when the raid is cancelled. A waiting step resumes outside the lock.</summary>
        public TaskCompletionSource Cancellation { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool StopHeld { get; set; }

        public bool StreamStopped { get; set; }

        public ITimer? Expiry { get; set; }
    }
}
