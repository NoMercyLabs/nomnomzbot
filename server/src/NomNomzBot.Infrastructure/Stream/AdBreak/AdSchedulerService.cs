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

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.AdScheduler;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Stream.AdScheduler;
using NomNomzBot.Domain.Stream.Entities;

namespace NomNomzBot.Infrastructure.Stream.AdBreak;

/// <summary>
/// Places the ads of live channels by their policy. Per live channel with an acting policy it reads the Helix ad
/// schedule every 30 seconds, asks <see cref="AdPolicyDecider"/> what to do about the next ad, and snoozes it or
/// starts a commercial. Every action and refusal is saved on the policy row for the dashboard. A refusal Twitch
/// will repeat (no scope, no rights) blocks the channel until the streamer saves the policy; any other refusal
/// backs the channel off for 10 minutes. An offline channel, and a channel that is off or only warns, cost no call.
/// </summary>
[Platform.RegisteredByHand]
public sealed class AdSchedulerService : IAdSchedulerService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Backoff = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan AfterCommercial = TimeSpan.FromSeconds(60);

    // Only the worker's single loop calls ProcessAsync, so the state needs no lock.
    private readonly Dictionary<Guid, ChannelState> _states = [];

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IChannelRegistry _registry;
    private readonly IChannelActivitySignal _signal;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AdSchedulerService> _logger;

    public AdSchedulerService(
        IServiceScopeFactory scopeFactory,
        IChannelRegistry registry,
        IChannelActivitySignal signal,
        TimeProvider timeProvider,
        ILogger<AdSchedulerService> logger
    )
    {
        _scopeFactory = scopeFactory;
        _registry = registry;
        _signal = signal;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task ProcessAsync(CancellationToken cancellationToken)
    {
        List<ChannelContext> live = [.. _registry.GetLiveChannels()];
        HashSet<Guid> liveIds = [.. live.Select(c => c.BroadcasterId)];
        foreach (Guid gone in _states.Keys.Where(id => !liveIds.Contains(id)).ToList())
            _states.Remove(gone);

        foreach (ChannelContext channel in live)
        {
            try
            {
                await ProcessChannelAsync(channel, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Ad scheduler for channel {Channel} failed",
                    channel.BroadcasterId
                );
            }
        }
    }

    private async Task ProcessChannelAsync(
        ChannelContext channel,
        CancellationToken cancellationToken
    )
    {
        if (channel.WentLiveAt is not DateTimeOffset streamStart)
            return;

        using IServiceScope scope = _scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        AdSchedulePolicy? policy = await db.AdSchedulePolicies.FirstOrDefaultAsync(
            p => p.BroadcasterId == channel.BroadcasterId,
            cancellationToken
        );
        if (policy is null || policy.ErrorBlocked || !Acts(policy.Mode))
            return;

        DateTimeOffset now = _timeProvider.GetUtcNow();
        ChannelState state = StateFor(channel.BroadcasterId, streamStart);
        if (now < state.PauseUntil)
            return;

        if (policy.SnoozesStreamStart != streamStart)
        {
            policy.SnoozesStreamStart = streamStart;
            policy.SnoozesUsed = 0;
        }

        ITwitchTokenResolver tokens =
            scope.ServiceProvider.GetRequiredService<ITwitchTokenResolver>();
        ITwitchAdsApi ads = scope.ServiceProvider.GetRequiredService<ITwitchHelixClient>().Ads;

        if (state.NextPollAt <= now)
        {
            state.NextPollAt = now + PollInterval;
            if (!await PollAsync(channel, policy, state, now, tokens, ads, cancellationToken))
            {
                await db.SaveChangesAsync(cancellationToken);
                return;
            }
        }

        if (state.Schedule is not { } schedule)
        {
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        AdDecision decision = AdPolicyDecider.Decide(
            policy,
            _signal.GetSnapshot(channel.BroadcasterId, now),
            FromUnix(schedule.NextAdAt),
            schedule.SnoozeCount,
            now,
            LastAdOrStreamStart(schedule, streamStart)
        );
        await ActAsync(channel, policy, state, schedule, decision, now, ads, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<bool> PollAsync(
        ChannelContext channel,
        AdSchedulePolicy policy,
        ChannelState state,
        DateTimeOffset now,
        ITwitchTokenResolver tokens,
        ITwitchAdsApi ads,
        CancellationToken cancellationToken
    )
    {
        state.Schedule = null;
        if (
            !await tokens.HasScopeAsync(
                channel.BroadcasterId,
                TwitchScopes.ChannelReadAds,
                cancellationToken
            )
        )
        {
            Refuse(policy, state, TwitchErrorCodes.MissingScope, now);
            return false;
        }

        Result<TwitchAdSchedule> result = await ads.GetAdScheduleAsync(
            channel.BroadcasterId,
            cancellationToken
        );
        if (result.IsFailure)
        {
            Refuse(policy, state, result.ErrorCode, now);
            return false;
        }

        state.Schedule = result.Value;
        _signal.RecordNextAd(channel.BroadcasterId, FromUnix(result.Value.NextAdAt));
        ClearError(policy);
        return true;
    }

    private async Task ActAsync(
        ChannelContext channel,
        AdSchedulePolicy policy,
        ChannelState state,
        TwitchAdSchedule schedule,
        AdDecision decision,
        DateTimeOffset now,
        ITwitchAdsApi ads,
        CancellationToken cancellationToken
    )
    {
        switch (decision.Action)
        {
            case AdAction.Snooze:
                Result<TwitchAdSnooze> snooze = await ads.SnoozeNextAdAsync(
                    channel.BroadcasterId,
                    cancellationToken
                );
                if (snooze.IsFailure)
                {
                    Refuse(policy, state, snooze.ErrorCode, now);
                    return;
                }

                policy.SnoozesUsed++;
                state.Schedule = schedule with
                {
                    SnoozeCount = snooze.Value.SnoozeCount,
                    SnoozeRefreshAt = snooze.Value.SnoozeRefreshAt,
                    NextAdAt = snooze.Value.NextAdAt,
                };
                _signal.RecordNextAd(channel.BroadcasterId, FromUnix(snooze.Value.NextAdAt));
                Record(policy, decision, now);
                return;

            case AdAction.Start:
                int length = (schedule.Duration > 0) switch
                {
                    true => schedule.Duration,
                    false => AdSchedulerDefaults.FallbackCommercialSeconds,
                };
                Result<TwitchCommercial> started = await ads.StartCommercialAsync(
                    channel.BroadcasterId,
                    length,
                    cancellationToken
                );
                if (started.IsFailure)
                {
                    Refuse(policy, state, started.ErrorCode, now);
                    return;
                }

                state.Schedule = null;
                state.PauseUntil = now + TimeSpan.FromSeconds(length) + AfterCommercial;
                state.NextPollAt = state.PauseUntil;
                Record(policy, decision, now);
                return;

            default:
                // A quiet pass leaves no record; a refusal to act (limit reached) is saved once per change.
                if (decision.Code is not null && decision.Code != policy.LastDecision)
                    Record(policy, decision, now);
                return;
        }
    }

    private static void Record(AdSchedulePolicy policy, AdDecision decision, DateTimeOffset now)
    {
        policy.LastDecision = decision.Code;
        policy.LastDecisionReason = decision.Reason;
        policy.LastDecisionAt = now;
        ClearError(policy);
    }

    private void Refuse(
        AdSchedulePolicy policy,
        ChannelState state,
        string? errorCode,
        DateTimeOffset now
    )
    {
        string code = errorCode ?? TwitchErrorCodes.TwitchError;
        policy.LastError = code;
        policy.LastErrorAt = now;
        policy.ErrorBlocked =
            code
                is TwitchErrorCodes.MissingScope
                    or TwitchErrorCodes.Unauthorized
                    or TwitchErrorCodes.Forbidden
                    or TwitchErrorCodes.NoToken;
        state.PauseUntil = now + Backoff;
        _logger.LogWarning(
            "Twitch refused the ad scheduler for channel {Channel}: {Error}",
            policy.BroadcasterId,
            code
        );
    }

    private static void ClearError(AdSchedulePolicy policy)
    {
        if (policy.ErrorBlocked)
            return;

        policy.LastError = null;
        policy.LastErrorAt = null;
    }

    private ChannelState StateFor(Guid broadcasterId, DateTimeOffset streamStart)
    {
        if (
            _states.TryGetValue(broadcasterId, out ChannelState? state)
            && state.StreamStart == streamStart
        )
            return state;

        state = new(streamStart);
        _states[broadcasterId] = state;
        return state;
    }

    private static bool Acts(AdSchedulerMode mode) =>
        mode is AdSchedulerMode.DelayOnly or AdSchedulerMode.Full;

    /// <summary>The pace of the ads-per-hour target counts from the last ad of this stream, or from going live.</summary>
    private static DateTimeOffset LastAdOrStreamStart(
        TwitchAdSchedule schedule,
        DateTimeOffset streamStart
    )
    {
        DateTimeOffset? lastAd = FromUnix(schedule.LastAdAt);
        return lastAd is DateTimeOffset ran && ran > streamStart ? ran : streamStart;
    }

    private static DateTimeOffset? FromUnix(int seconds) =>
        seconds > 0 ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;

    private sealed class ChannelState(DateTimeOffset streamStart)
    {
        public DateTimeOffset StreamStart { get; } = streamStart;
        public DateTimeOffset NextPollAt { get; set; }
        public DateTimeOffset PauseUntil { get; set; }
        public TwitchAdSchedule? Schedule { get; set; }
    }
}
