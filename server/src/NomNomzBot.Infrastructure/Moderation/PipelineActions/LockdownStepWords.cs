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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Domain.Moderation.SpamDefense;

namespace NomNomzBot.Infrastructure.Moderation.PipelineActions;

/// <summary>What the start, extend and end lockdown steps share.</summary>
internal static class LockdownStepWords
{
    public const string MinutesVariable = "lockdown.minutes";

    /// <summary>Keeps the whole minutes the lockdown still lasts for later steps, and returns them.</summary>
    public static int StoreMinutesLeft(
        PipelineExecutionContext ctx,
        LockdownWindowStatus window,
        TimeProvider time
    )
    {
        double left = (window.ExpiresAt - time.GetUtcNow()).TotalMinutes;
        int minutes = (int)Math.Max(0, Math.Ceiling(left));
        ctx.Variables[MinutesVariable] = minutes.ToString(CultureInfo.InvariantCulture);
        return minutes;
    }

    /// <summary>The settings as a streamer calls them, with commas.</summary>
    public static string NamesOf(IEnumerable<LockdownControl> controls) =>
        string.Join(", ", controls.Select(NameOf));

    private static string NameOf(LockdownControl control) =>
        control switch
        {
            LockdownControl.ShieldMode => "Shield Mode",
            LockdownControl.FollowersOnly => "followers only",
            LockdownControl.SlowMode => "slow mode",
            LockdownControl.UniqueChat => "unique messages only",
            LockdownControl.SubscribersOnly => "subscribers only",
            LockdownControl.StrictAutoMod => "strict AutoMod",
            _ => control.ToString(),
        };
}
