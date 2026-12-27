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

using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Contracts.Twitch;

namespace NomNomzBot.Infrastructure.Platform.Templating.Helpers.Broadcast;

/// <summary>How an <c>ad.*</c> row reads the ad schedule.</summary>
internal static class AdRows
{
    private const string Source = "ads";

    /// <summary>A row over the ad schedule; no value (Twitch is down) prints the token as written.</summary>
    public static BroadcastRow<AdData> Over(
        string key,
        string sample,
        Func<TwitchAdSchedule, BroadcastCall<AdData>, string?> print
    ) =>
        BroadcastRow<AdData>.Of(
            key,
            sample,
            Source,
            TemplateHelperFreshness.Cached,
            async call =>
                await call.Data.ScheduleAsync(call.Ct) switch
                {
                    { } schedule => print(schedule, call),
                    _ => null,
                }
        );

    /// <summary>A row over a moment of the schedule (unix seconds, 0 when there is none).</summary>
    public static BroadcastRow<AdData> AtMoment(
        string key,
        string sample,
        Func<TwitchAdSchedule, int> moment,
        Func<DateTimeOffset, BroadcastCall<AdData>, string> print
    ) =>
        Over(
            key,
            sample,
            (schedule, call) =>
                moment(schedule) switch
                {
                    > 0 and int unix => print(DateTimeOffset.FromUnixTimeSeconds(unix), call),
                    _ => null,
                }
        );

    /// <summary>A row over the next ad; no value when none is planned.</summary>
    public static BroadcastRow<AdData> AtNextAd(
        string key,
        string sample,
        Func<DateTimeOffset, BroadcastCall<AdData>, string> print
    ) =>
        Over(
            key,
            sample,
            (schedule, call) =>
                IsPlanned(schedule, call) switch
                {
                    true => print(DateTimeOffset.FromUnixTimeSeconds(schedule.NextAdAt), call),
                    false => null,
                }
        );

    /// <summary>Twitch can still name an ad that already ran: a time that has passed is not a next ad.</summary>
    public static bool IsPlanned(TwitchAdSchedule schedule, BroadcastCall<AdData> call) =>
        schedule.NextAdAt > call.Now.ToUnixTimeSeconds();
}
