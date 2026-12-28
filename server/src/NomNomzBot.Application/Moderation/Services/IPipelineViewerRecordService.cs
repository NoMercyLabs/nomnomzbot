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
/// The pipeline steps that change what the channel keeps about one viewer. Each call acts as the channel owner
/// through the same services the dashboard uses. The streamer and the bot are refused; a restriction also refuses
/// a moderator. Taking a restriction away is always allowed.
/// </summary>
public interface IPipelineViewerRecordService
{
    Task<Result> AddNoteAsync(
        Guid broadcasterId,
        PipelinePerson person,
        CreateUserNoteRequest note,
        CancellationToken ct = default
    );

    /// <summary>Sets the bot-side standing: muted, shadowbanned or blacklisted.</summary>
    Task<Result> SetStandingAsync(
        Guid broadcasterId,
        PipelinePerson person,
        string standing,
        string? reason,
        CancellationToken ct = default
    );

    Task<Result> ClearStandingAsync(
        Guid broadcasterId,
        PipelinePerson person,
        CancellationToken ct = default
    );

    /// <summary>Sets the level the People page shows. The viewer must be known to the bot.</summary>
    Task<Result> SetTrustAsync(
        Guid broadcasterId,
        PipelinePerson person,
        string level,
        CancellationToken ct = default
    );

    /// <summary>Flags the viewer on Twitch: active_monitoring or restricted.</summary>
    Task<Result> SetSuspiciousAsync(
        Guid broadcasterId,
        PipelinePerson person,
        string status,
        CancellationToken ct = default
    );

    Task<Result> ClearSuspiciousAsync(
        Guid broadcasterId,
        PipelinePerson person,
        CancellationToken ct = default
    );

    /// <summary>Forgets the viewer's earlier offenses, so the next one starts at the first step.</summary>
    Task<Result> ResetEscalationAsync(
        Guid broadcasterId,
        PipelinePerson person,
        CancellationToken ct = default
    );
}
