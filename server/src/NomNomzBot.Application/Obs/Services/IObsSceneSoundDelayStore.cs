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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;

namespace NomNomzBot.Application.Obs.Services;

/// <summary>The sound delays a channel saved per scene. A source that is not in the list was never saved.</summary>
public interface IObsSceneSoundDelayStore
{
    Task<IReadOnlyList<ObsSceneSoundDelayDto>> GetAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Saves the delay of one source for one scene, in place of an older one. A delay outside
    /// <see cref="ObsSyncOffsetLimits"/> or an empty name fails with <c>VALIDATION_FAILED</c>.
    /// </summary>
    Task<Result> SaveAsync(
        Guid broadcasterId,
        ObsSceneSoundDelayDto delay,
        CancellationToken ct = default
    );

    /// <summary>Forgets the delay of one source for one scene; one that is already gone is no error.</summary>
    Task<Result> ForgetAsync(
        Guid broadcasterId,
        string sceneName,
        string inputName,
        CancellationToken ct = default
    );
}
