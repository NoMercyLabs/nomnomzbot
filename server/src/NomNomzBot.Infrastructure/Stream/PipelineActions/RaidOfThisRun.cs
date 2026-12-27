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
using NomNomzBot.Application.Raids;

namespace NomNomzBot.Infrastructure.Stream.PipelineActions;

/// <summary>
/// The raid that a <c>start_raid</c> step of this run started. The run keeps the start of that raid in its
/// variables, so a later step asks <see cref="IOutgoingRaidStreamGate"/> about this raid and never about a newer one.
/// </summary>
internal static class RaidOfThisRun
{
    private const string StartedAtVariable = "raid.started_at_utc_ticks";
    private const string CancelledText = "The raid was canceled.";

    internal static void Remember(PipelineExecutionContext ctx, DateTimeOffset startedAt) =>
        ctx.Variables[StartedAtVariable] = startedAt.UtcTicks.ToString(
            CultureInfo.InvariantCulture
        );

    /// <summary>The failure that ends the run when its raid was cancelled, or null when the run goes on.</summary>
    internal static ActionResult? FailIfCancelled(
        IOutgoingRaidStreamGate gate,
        PipelineExecutionContext ctx
    )
    {
        if (StartedAt(ctx) is not { } startedAt || !gate.IsCancelled(ctx.BroadcasterId, startedAt))
            return null;

        return Cancelled(ctx);
    }

    /// <summary>Waits the whole time and returns null, or returns the failure at once when the raid of this run is cancelled.</summary>
    internal static async Task<ActionResult?> WaitAsync(
        IOutgoingRaidStreamGate gate,
        PipelineExecutionContext ctx,
        TimeSpan duration
    )
    {
        // A run without a raid of its own matches no raid, so it only waits.
        bool waited = await gate.WaitUnlessCancelledAsync(
            ctx.BroadcasterId,
            StartedAt(ctx) ?? DateTimeOffset.MinValue,
            duration,
            ctx.CancellationToken
        );
        return waited switch
        {
            true => null,
            false => Cancelled(ctx),
        };
    }

    private static ActionResult Cancelled(PipelineExecutionContext ctx)
    {
        ctx.FailureReply = CancelledText;
        return ActionResult.Failure(CancelledText);
    }

    private static DateTimeOffset? StartedAt(PipelineExecutionContext ctx)
    {
        if (
            !ctx.Variables.TryGetValue(StartedAtVariable, out string? rawTicks)
            || !long.TryParse(rawTicks, CultureInfo.InvariantCulture, out long ticks)
            || ticks < DateTimeOffset.MinValue.Ticks
            || ticks > DateTimeOffset.MaxValue.Ticks
        )
            return null;

        return new DateTimeOffset(ticks, TimeSpan.Zero);
    }
}
