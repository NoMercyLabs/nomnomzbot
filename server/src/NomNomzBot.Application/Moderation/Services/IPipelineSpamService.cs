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
using NomNomzBot.Application.Moderation.Dtos;

namespace NomNomzBot.Application.Moderation.Services;

/// <summary>
/// The pipeline steps that take back what the spam filter did. Each call acts as the channel owner through the same
/// service the dashboard uses. Nothing to take back is a failure, so the run says so.
/// </summary>
public interface IPipelineSpamService
{
    /// <summary>
    /// Undoes the newest spam catch that still stands and returns whose it was.
    /// </summary>
    /// <param name="viewer">Only a catch of this viewer; null takes the newest catch of the channel.</param>
    Task<Result<PipelinePerson>> UndoCatchAsync(
        Guid broadcasterId,
        PipelinePerson? viewer,
        CancellationToken ct = default
    );

    /// <summary>Restores the newest group of blocked follow bots that still has a blocked account.</summary>
    Task<Result<FollowBotRestoreDto>> RestoreLastFollowBotsAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );
}
