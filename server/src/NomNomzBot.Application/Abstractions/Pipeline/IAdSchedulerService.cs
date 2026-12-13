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

namespace NomNomzBot.Application.Abstractions.Pipeline;

/// <summary>
/// Places the ads of live channels by the channel's policy: it snoozes the next ad while chat is busy or after a big
/// moment, and starts one when chat is quiet and the streamer opted in to full mode.
/// </summary>
public interface IAdSchedulerService
{
    /// <summary>One pass over every live channel with a policy that acts.</summary>
    Task ProcessAsync(CancellationToken cancellationToken);
}
