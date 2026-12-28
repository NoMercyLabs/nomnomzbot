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
using NomNomzBot.Domain.Obs.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Obs.EventHandlers;

/// <summary>
/// Puts back the sound delays saved for a scene when that scene goes live. A scene without saved delays, and a
/// source that is not saved for the scene, keep the delay they have.
/// </summary>
public sealed class ObsSceneSoundDelayRestorer(
    IObsSceneSoundDelayStore delays,
    IObsControlService obs,
    ILogger<ObsSceneSoundDelayRestorer> logger
) : IEventHandler<ObsDashboardStateChangedEvent>
{
    public async Task HandleAsync(
        ObsDashboardStateChangedEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        if (@event.Kind != ObsStateKinds.ProgramScene)
            return;

        IReadOnlyList<ObsSceneSoundDelayDto> saved = await delays.GetAsync(
            @event.BroadcasterId,
            cancellationToken
        );
        foreach (
            ObsSceneSoundDelayDto delay in saved.Where(one => one.SceneName == @event.SceneName)
        )
        {
            Result written = await obs.SetInputSyncOffsetAsync(
                @event.BroadcasterId,
                delay.InputName,
                delay.SyncOffsetMs,
                cancellationToken
            );
            if (written.IsFailure)
                logger.LogWarning(
                    "The saved sound delay of {Input} for scene {Scene} was not put back for {Channel}: {Reason}",
                    delay.InputName,
                    delay.SceneName,
                    @event.BroadcasterId,
                    written.ErrorMessage
                );
        }
    }
}
