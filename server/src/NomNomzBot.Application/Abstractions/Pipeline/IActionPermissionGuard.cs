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

using System.Text.Json;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Commands.ValueObjects;

namespace NomNomzBot.Application.Abstractions.Pipeline;

/// <summary>
/// A pipeline action needs the same permission as the REST route that does the same thing. This is the one check
/// for every way a caller can reach an action: running it directly, saving it in a pipeline, or running a draft.
/// With no acting user (a script or a widget) only what a moderator may do passes. A refusal fails with
/// <c>FORBIDDEN</c>.
/// </summary>
public interface IActionPermissionGuard
{
    Task<Result> CheckActionAsync(
        Guid broadcasterId,
        Guid? actingUserId,
        string actionType,
        IReadOnlyDictionary<string, JsonElement>? parameters,
        CancellationToken cancellationToken = default
    );

    /// <summary>Checks every action a binding target reaches: one action, a pipeline, or a command.</summary>
    Task<Result> CheckTargetAsync(
        Guid broadcasterId,
        Guid? actingUserId,
        BindingTarget target,
        CancellationToken cancellationToken = default
    );

    /// <summary>Checks every action in a pipeline graph, nested blocks and <c>run_pipeline</c> targets included.</summary>
    Task<Result> CheckGraphAsync(
        Guid broadcasterId,
        Guid? actingUserId,
        string? graphJson,
        CancellationToken cancellationToken = default
    );
}
