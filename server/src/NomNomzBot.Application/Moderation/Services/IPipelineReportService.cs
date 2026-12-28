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

/// <summary>The pipeline step that puts a viewer on the list of reports the moderators work through.</summary>
public interface IPipelineReportService
{
    /// <summary>
    /// Files the report in the name of the person who started the run. Twitch only. It bans nobody: a moderator
    /// decides what happens next.
    /// </summary>
    Task<Result> FileAsync(
        PipelineExecutionContext run,
        PipelinePerson person,
        string reason,
        CancellationToken ct = default
    );
}
