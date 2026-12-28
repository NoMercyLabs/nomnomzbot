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

namespace NomNomzBot.Application.Moderation.Services;

/// <summary>The channel's switch for automatic shoutouts, for the dashboard and for the pipeline step.</summary>
public interface IAutoShoutoutSwitchService
{
    /// <summary>Turns the automatic shoutouts of one channel on or off. An open dashboard follows at once.</summary>
    Task<Result> SetAsync(Guid broadcasterId, bool on, CancellationToken ct = default);
}
