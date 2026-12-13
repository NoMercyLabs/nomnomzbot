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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.AdScheduler;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Stream.AdScheduler;
using NomNomzBot.Domain.Stream.Entities;

namespace NomNomzBot.Infrastructure.Stream.AdBreak;

/// <summary>Reads and saves the channel's ad scheduler policy. A channel with no row is off with the default values.</summary>
[Platform.RegisteredByHand]
public sealed class AdSchedulerPolicyService : IAdSchedulerPolicyService
{
    private readonly IApplicationDbContext _db;
    private readonly IChannelActivitySignal _signal;
    private readonly TimeProvider _timeProvider;

    public AdSchedulerPolicyService(
        IApplicationDbContext db,
        IChannelActivitySignal signal,
        TimeProvider timeProvider
    )
    {
        _db = db;
        _signal = signal;
        _timeProvider = timeProvider;
    }

    public async Task<AdSchedulerStatusDto> GetAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken
    )
    {
        AdSchedulePolicy? row = await Find(broadcasterId, cancellationToken);
        return ToStatus(broadcasterId, row);
    }

    public async Task<Result<AdSchedulerStatusDto>> UpdateAsync(
        Guid broadcasterId,
        AdSchedulerSettingsDto settings,
        CancellationToken cancellationToken
    )
    {
        if (!InRange(settings))
            return Result.Failure<AdSchedulerStatusDto>(
                "A value is out of range, or the quiet limit is not below the busy limit.",
                AdSchedulerErrorCodes.OutOfRange
            );

        if (settings is { Mode: AdSchedulerMode.Full, FullModeOptIn: false })
            return Result.Failure<AdSchedulerStatusDto>(
                "Full mode needs the explicit opt-in.",
                AdSchedulerErrorCodes.FullModeNeedsOptIn
            );

        AdSchedulePolicy? row = await Find(broadcasterId, cancellationToken);
        if (row is null)
        {
            row = new() { Id = Guid.CreateVersion7(), BroadcasterId = broadcasterId };
            _db.AdSchedulePolicies.Add(row);
        }

        Apply(row, settings);
        await _db.SaveChangesAsync(cancellationToken);
        return Result.Success(ToStatus(broadcasterId, row));
    }

    private Task<AdSchedulePolicy?> Find(Guid broadcasterId, CancellationToken cancellationToken) =>
        _db.AdSchedulePolicies.FirstOrDefaultAsync(
            p => p.BroadcasterId == broadcasterId,
            cancellationToken
        );

    private static bool InRange(AdSchedulerSettingsDto s) =>
        s.QuietMessagesPerMinute >= 0
        && s.BusyMessagesPerMinute is >= 1 and <= AdSchedulerDefaults.MaxMessagesPerMinute
        && s.QuietMessagesPerMinute < s.BusyMessagesPerMinute
        && s.HoldOffMinutes is >= 0 and <= AdSchedulerDefaults.MaxHoldOffMinutes
        && s.MaxSnoozesPerStream is >= 0 and <= AdSchedulerDefaults.MaxSnoozeLimit
        && s.TargetAdsPerHour is >= 0 and <= AdSchedulerDefaults.MaxTargetAdsPerHour
        && Enum.IsDefined(s.Mode);

    /// <summary>A save is the streamer's answer to a refusal, so it clears the error and lets the scheduler try again.</summary>
    private static void Apply(AdSchedulePolicy row, AdSchedulerSettingsDto s)
    {
        row.Mode = s.Mode;
        row.FullModeOptIn = s.FullModeOptIn;
        row.BusyMessagesPerMinute = s.BusyMessagesPerMinute;
        row.QuietMessagesPerMinute = s.QuietMessagesPerMinute;
        row.HoldOffMinutes = s.HoldOffMinutes;
        row.MaxSnoozesPerStream = s.MaxSnoozesPerStream;
        row.TargetAdsPerHour = s.TargetAdsPerHour;
        row.HoldOffOnRaid = s.HoldOffOnRaid;
        row.HoldOffOnHypeTrain = s.HoldOffOnHypeTrain;
        row.HoldOffOnSubBurst = s.HoldOffOnSubBurst;
        row.HoldOffOnGoal = s.HoldOffOnGoal;
        row.ErrorBlocked = false;
        row.LastError = null;
        row.LastErrorAt = null;
    }

    private AdSchedulerStatusDto ToStatus(Guid broadcasterId, AdSchedulePolicy? row)
    {
        ChannelActivitySnapshot activity = _signal.GetSnapshot(
            broadcasterId,
            _timeProvider.GetUtcNow()
        );
        AdSchedulePolicy policy = row ?? new();
        return new(
            new(
                policy.Mode,
                policy.FullModeOptIn,
                policy.BusyMessagesPerMinute,
                policy.QuietMessagesPerMinute,
                policy.HoldOffMinutes,
                policy.MaxSnoozesPerStream,
                policy.TargetAdsPerHour,
                policy.HoldOffOnRaid,
                policy.HoldOffOnHypeTrain,
                policy.HoldOffOnSubBurst,
                policy.HoldOffOnGoal
            ),
            new(
                activity.MessagesPerMinute,
                activity.UniqueChatters,
                activity.BaselineMessagesPerMinute
            ),
            activity.NextAdAt,
            policy.LastDecision,
            policy.LastDecisionReason,
            policy.LastDecisionAt,
            policy.LastError,
            policy.LastErrorAt,
            policy.ErrorBlocked,
            [
                .. AdControlSupport.Platforms.Select(p => new AdSchedulerPlatformDto(
                    p,
                    AdControlSupport.IsSupported(p)
                )),
            ]
        );
    }
}
