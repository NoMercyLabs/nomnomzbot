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

namespace NomNomzBot.Application.Games.Services;

/// <summary>
/// Decides whether a live round may open: its overlay must be connected (a dashboard preview does not count) and,
/// when the OBS bridge is connected, the OBS source showing it must be on stream. A refusal carries a distinct
/// error code and warns the streamer; it never throws.
/// </summary>
public interface ILiveGameStartGate
{
    Task<Result> CheckAsync(
        Guid broadcasterId,
        string gameName,
        Guid? overlayWidgetId,
        CancellationToken ct = default
    );
}
