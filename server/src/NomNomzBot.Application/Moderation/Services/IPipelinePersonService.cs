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

using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;

namespace NomNomzBot.Application.Moderation.Services;

/// <summary>
/// The pipeline steps that lift a ban or change a viewer's role. Each call acts as the channel owner through the
/// same services the dashboard uses; on a Twitch channel that is not signed up nothing is sent.
/// </summary>
public interface IPipelinePersonService
{
    /// <summary>
    /// Finds the viewer a step names by id, login or display name. An empty name, a variable that was not filled
    /// in, and a name nobody has are failures: never everyone, and never the person who started the run.
    /// </summary>
    Task<Result<PipelinePerson>> FindAsync(
        PipelineExecutionContext run,
        string? typed,
        CancellationToken ct = default
    );

    Task<Result> UnbanAsync(
        Guid broadcasterId,
        PipelinePerson person,
        CancellationToken ct = default
    );

    /// <summary>Makes the viewer a moderator or takes it away. Refuses the streamer and the bot.</summary>
    Task<Result> SetModeratorAsync(
        Guid broadcasterId,
        PipelinePerson person,
        bool on,
        CancellationToken ct = default
    );

    /// <summary>Makes the viewer a VIP or takes it away. Twitch only. Refuses the streamer and the bot.</summary>
    Task<Result> SetVipAsync(
        Guid broadcasterId,
        PipelinePerson person,
        bool on,
        CancellationToken ct = default
    );
}
