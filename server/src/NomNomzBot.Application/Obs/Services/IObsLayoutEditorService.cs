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

using NomNomzBot.Application.Abstractions.Platform;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;

namespace NomNomzBot.Application.Obs.Services;

/// <summary>
/// The visual editor's OBS surface: the scene layout read, the input kinds and typed layout edits. All answer
/// <c>FEATURE_DISABLED</c> unless the platform flag <see cref="ClientVisibleFlags.VisualEditor"/> is on for the
/// channel. The editor never switches the Program or the Preview scene; only the streamer does that.
/// </summary>
public interface IObsLayoutEditorService
{
    /// <summary>Every scene with its items placed, as OBS draws them. Changes nothing in OBS.</summary>
    Task<Result<ObsSceneLayoutDto>> GetSceneLayoutAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );

    /// <summary>The input kinds OBS offers, each with the settings a new input of that kind starts with.</summary>
    Task<Result<IReadOnlyList<ObsInputKindDto>>> GetInputKindsAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Checks every edit before anything is written (<c>VALIDATION_FAILED</c>, nothing sent), then runs them in
    /// order and stops at the first failure; the edits after it are skipped. Each outcome names the scenes the edit
    /// reaches. A dry run answers the checks and the reach and writes nothing. <paramref name="overlayOrigin"/> is
    /// the public origin a widget's address is built on; the address goes to OBS only.
    /// </summary>
    Task<Result<ObsLayoutEditsResult>> ApplyEditsAsync(
        Guid broadcasterId,
        ObsLayoutEditsRequest request,
        string overlayOrigin,
        CancellationToken ct = default
    );
}
