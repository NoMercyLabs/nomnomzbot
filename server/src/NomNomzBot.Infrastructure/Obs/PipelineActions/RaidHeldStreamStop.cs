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

using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Raids;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Stream.PipelineActions;

namespace NomNomzBot.Infrastructure.Obs.PipelineActions;

/// <summary>
/// How an OBS step that can end the broadcast meets <see cref="IOutgoingRaidStreamGate"/>: which OBS
/// requests end the stream, and the calm result a held or repeated stop returns instead of calling OBS.
/// </summary>
internal static class RaidHeldStreamStop
{
    // A toggle during a raid can only end the stream: a raid needs a live channel.
    private static readonly HashSet<string> StreamEndingRequests = new(StringComparer.Ordinal)
    {
        "StopStream",
        "ToggleStream",
    };

    internal static bool EndsStream(string requestType) =>
        StreamEndingRequests.Contains(requestType);

    internal static bool EndsStream(ObsToggle toggle) =>
        toggle is ObsToggle.Stop or ObsToggle.Toggle;

    /// <summary>
    /// Asks the gate; the result of a stop that must not reach OBS now, or null when the stop runs now. A run
    /// whose own raid was cancelled never stops the stream, whatever step it waited in: that is a failure.
    /// </summary>
    internal static async Task<ActionResult?> SkipAsync(
        IOutgoingRaidStreamGate raids,
        MainChannelLookup mainChannel,
        PipelineExecutionContext ctx
    ) =>
        RaidOfThisRun.FailIfCancelled(raids, ctx)
        ?? AskGate(raids, await mainChannel.OfAsync(ctx.BroadcasterId, ctx.CancellationToken));

    /// <summary>Tells the gate that OBS ended the stream. The raid belongs to the main channel, whichever chat asked.</summary>
    internal static async Task StoppedAsync(
        IOutgoingRaidStreamGate raids,
        MainChannelLookup mainChannel,
        PipelineExecutionContext ctx
    ) => raids.StreamStopped(await mainChannel.OfAsync(ctx.BroadcasterId, ctx.CancellationToken));

    private static ActionResult? AskGate(IOutgoingRaidStreamGate raids, Guid broadcasterId) =>
        raids.RequestStreamStop(broadcasterId) switch
        {
            StreamStopDecision.Held => ActionResult.Success(
                "stream stop held until Twitch commits the raid"
            ),
            StreamStopDecision.AlreadyStopped => ActionResult.Success(
                "stream already stopped for the committed raid"
            ),
            _ => null,
        };
}
