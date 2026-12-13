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

using System.Globalization;
using NomNomzBot.Application.AdScheduler;
using NomNomzBot.Domain.Stream.AdScheduler;
using NomNomzBot.Domain.Stream.Entities;

namespace NomNomzBot.Infrastructure.Stream.AdBreak;

/// <summary>What the scheduler does about the next ad.</summary>
public enum AdAction
{
    None = 0,
    Snooze = 1,
    Start = 2,
}

/// <summary>
/// An action (or a reason to do nothing) with its decision code and raw reason. A <see cref="AdAction.None"/> with a
/// null <see cref="Code"/> is a quiet pass that leaves no record.
/// </summary>
public sealed record AdDecision(AdAction Action, string? Code, string? Reason)
{
    public static readonly AdDecision Nothing = new(AdAction.None, null, null);
}

/// <summary>The rules of the policy as one pure function, so each rule is tested without Twitch or a clock.</summary>
public static class AdPolicyDecider
{
    private static readonly TimeSpan Horizon = TimeSpan.FromMinutes(
        AdSchedulerDefaults.HorizonMinutes
    );

    public static AdDecision Decide(
        AdSchedulePolicy policy,
        ChannelActivitySnapshot activity,
        DateTimeOffset? nextAd,
        int twitchSnoozesLeft,
        DateTimeOffset now,
        DateTimeOffset lastAdOrStreamStart
    )
    {
        if (policy.Mode is not (AdSchedulerMode.DelayOnly or AdSchedulerMode.Full))
            return AdDecision.Nothing;

        if (nextAd is DateTimeOffset pending && pending <= now)
            return AdDecision.Nothing;

        if (nextAd is not DateTimeOffset due || due - now > Horizon)
            return StartForTarget(policy, activity, lastAdOrStreamStart, now);

        (AdHoldOffKind Kind, int MinutesAgo)? holdOff = ActiveHoldOff(policy, activity, now);
        if (holdOff is { } hold)
            return SnoozeIf(
                policy,
                twitchSnoozesLeft,
                $"hold_off_{KindKey(hold.Kind)}:{hold.MinutesAgo.ToString(CultureInfo.InvariantCulture)}",
                AdDecisionCodes.HeldOff
            );

        if (activity.MessagesPerMinute >= policy.BusyMessagesPerMinute)
            return SnoozeIf(
                policy,
                twitchSnoozesLeft,
                $"busy_chat:{Rate(activity)}",
                AdDecisionCodes.BusyLimitReached
            );

        if (MayStart(policy) && activity.MessagesPerMinute <= policy.QuietMessagesPerMinute)
            return new(AdAction.Start, AdDecisionCodes.Started, $"quiet_chat:{Rate(activity)}");

        return AdDecision.Nothing;
    }

    /// <summary>
    /// The ads-per-hour target pulls an ad forward when Twitch's next one is still far off and the channel is behind its
    /// pace: one ad per 60 / target minutes. It follows the same rules as any start: Full mode with the opt-in, no
    /// hold-off, quiet chat.
    /// </summary>
    private static AdDecision StartForTarget(
        AdSchedulePolicy policy,
        ChannelActivitySnapshot activity,
        DateTimeOffset lastAdOrStreamStart,
        DateTimeOffset now
    )
    {
        if (!MayStart(policy) || policy.TargetAdsPerHour <= 0)
            return AdDecision.Nothing;

        TimeSpan spacing = TimeSpan.FromMinutes(60.0 / policy.TargetAdsPerHour);
        bool behindTarget = now - lastAdOrStreamStart >= spacing;
        bool calm =
            ActiveHoldOff(policy, activity, now) is null
            && activity.MessagesPerMinute <= policy.QuietMessagesPerMinute;

        if (!behindTarget || !calm)
            return AdDecision.Nothing;

        return new(
            AdAction.Start,
            AdDecisionCodes.TargetStarted,
            $"target:{policy.TargetAdsPerHour.ToString(CultureInfo.InvariantCulture)}_per_hour"
        );
    }

    private static bool MayStart(AdSchedulePolicy policy) =>
        policy is { Mode: AdSchedulerMode.Full, FullModeOptIn: true };

    private static AdDecision SnoozeIf(
        AdSchedulePolicy policy,
        int twitchSnoozesLeft,
        string reason,
        string limitCode
    )
    {
        if (policy.SnoozesUsed >= policy.MaxSnoozesPerStream)
            return new(AdAction.None, limitCode, reason);

        if (twitchSnoozesLeft <= 0)
            return new(AdAction.None, AdDecisionCodes.NoSnoozeLeft, reason);

        return new(AdAction.Snooze, AdDecisionCodes.Snoozed, reason);
    }

    private static (AdHoldOffKind Kind, int MinutesAgo)? ActiveHoldOff(
        AdSchedulePolicy policy,
        ChannelActivitySnapshot activity,
        DateTimeOffset now
    )
    {
        TimeSpan window = TimeSpan.FromMinutes(policy.HoldOffMinutes);
        foreach ((AdHoldOffKind kind, DateTimeOffset at) in activity.LastEvents)
        {
            TimeSpan age = now - at;
            if (Enabled(policy, kind) && age >= TimeSpan.Zero && age < window)
                return (kind, (int)age.TotalMinutes);
        }

        return null;
    }

    private static bool Enabled(AdSchedulePolicy policy, AdHoldOffKind kind) =>
        kind switch
        {
            AdHoldOffKind.Raid => policy.HoldOffOnRaid,
            AdHoldOffKind.HypeTrain => policy.HoldOffOnHypeTrain,
            AdHoldOffKind.SubBurst => policy.HoldOffOnSubBurst,
            AdHoldOffKind.Goal => policy.HoldOffOnGoal,
            _ => false,
        };

    private static string KindKey(AdHoldOffKind kind) =>
        kind switch
        {
            AdHoldOffKind.Raid => "raid",
            AdHoldOffKind.HypeTrain => "hype_train",
            AdHoldOffKind.SubBurst => "sub_burst",
            AdHoldOffKind.Goal => "goal",
            _ => "event",
        };

    private static string Rate(ChannelActivitySnapshot activity) =>
        activity.MessagesPerMinute.ToString("0", CultureInfo.InvariantCulture);
}
