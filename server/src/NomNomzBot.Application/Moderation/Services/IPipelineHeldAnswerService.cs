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
/// The pipeline steps that answer something of one viewer that waits for a moderator. Each call acts as the channel
/// owner through the same services the dashboard uses. Nothing waiting is a failure, so the run says so.
/// </summary>
public interface IPipelineHeldAnswerService
{
    /// <summary>Answers the open unban request of the viewer. Twitch only; approving lifts the ban.</summary>
    Task<Result> AnswerUnbanRequestAsync(
        Guid broadcasterId,
        PipelinePerson person,
        bool approve,
        string? note,
        CancellationToken ct = default
    );
}
