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

using NomNomzBot.Application.Moderation.Dtos;

namespace NomNomzBot.Application.Moderation.Services;

/// <summary>Shows a person which accounts the raid defence holds back, so they can release them.</summary>
public interface IRaidWaveReviewService
{
    /// <summary>
    /// The waves that still hold accounts back, and the watch-only waves of the last day, newest first.
    /// </summary>
    Task<List<RaidWaveReviewDto>> ListAsync(Guid broadcasterId, CancellationToken ct = default);
}
