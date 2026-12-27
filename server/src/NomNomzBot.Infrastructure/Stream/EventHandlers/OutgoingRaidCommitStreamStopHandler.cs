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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Application.Raids;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Stream.Events;

namespace NomNomzBot.Infrastructure.Stream.EventHandlers;

/// <summary>
/// Twitch committed the raid (<see cref="OutgoingRaidEvent"/>): records the commit and runs a stream stop that a
/// pipeline step asked for during the countdown. Runs before the other handlers, so the <c>channel.raid.out</c>
/// flow's own stop step finds the stream already stopped and does nothing.
/// </summary>
public sealed class OutgoingRaidCommitStreamStopHandler(
    IOutgoingRaidStreamGate gate,
    IObsControlService obs,
    ILogger<OutgoingRaidCommitStreamStopHandler> logger
) : IEventHandler<OutgoingRaidEvent>, IOrderedEventHandler
{
    public int Order => -100;

    public async Task HandleAsync(OutgoingRaidEvent @event, CancellationToken ct = default)
    {
        bool stopOwed = gate.RaidCommitted(
            @event.BroadcasterId,
            new(@event.ToUserId, @event.ToDisplayName, @event.ViewerCount)
        );
        if (!stopOwed)
            return;

        Result stopped = await obs.SetStreamingAsync(@event.BroadcasterId, ObsToggle.Stop, ct);
        if (stopped.IsFailure)
        {
            logger.LogWarning(
                "Twitch committed the raid of {BroadcasterId}, but the held stream stop failed: {Error}",
                @event.BroadcasterId,
                stopped.ErrorMessage
            );
            return;
        }

        gate.StreamStopped(@event.BroadcasterId);
        logger.LogInformation(
            "Twitch committed the raid of {BroadcasterId} to {Target}; the held stream stop ran",
            @event.BroadcasterId,
            @event.ToLogin
        );
    }
}
