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
using NomNomzBot.Application.Widgets.Dtos;

namespace NomNomzBot.Application.Abstractions.Pipeline;

/// <summary>
/// One pipeline action to run as the channel owner. <paramref name="Caller"/> names who asked (a widget name, a
/// script) and <paramref name="RateLimitPartition"/> is the bucket that caller's calls share.
/// <paramref name="ActingUserId"/> is the signed-in person who asked; their own permissions decide what runs.
/// Without one, only what a moderator may do runs. <paramref name="CheckedWhenBound"/> is true only for a stored
/// binding, whose permissions are checked when a person saves it. <paramref name="AuthorUserId"/> only
/// narrows: a script or widget runs what a moderator may do AND what the person who saved it may do.
/// </summary>
public sealed record OwnerActionRequest(
    Guid BroadcasterId,
    string ActionType,
    IReadOnlyDictionary<string, JsonElement>? Parameters,
    IReadOnlyDictionary<string, string>? Variables,
    string Caller,
    string RateLimitPartition,
    Guid? ActingUserId = null,
    bool CheckedWhenBound = false,
    Guid? AuthorUserId = null
);

/// <summary>
/// Runs one registered pipeline action as the channel owner — the one executor behind both the widget invoke and
/// the script <c>actions.invoke</c> call. The channel owner must be allowed to run actions, and the action's own
/// permission is checked through <see cref="IActionPermissionGuard"/>.
/// </summary>
public interface IOwnerActionService
{
    /// <summary>
    /// Fails with <c>NOT_FOUND</c> for an unknown action type or channel, <c>FORBIDDEN</c> for an owner without
    /// the permission, and <c>RATE_LIMITED</c> for a caller that calls too often. A run that starts always
    /// returns an outcome, also when the action itself fails.
    /// </summary>
    Task<Result<WidgetActionOutcome>> RunAsync(
        OwnerActionRequest request,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The action permission check of <see cref="RunAsync"/> on its own, for a host call that does an action's
    /// work without running the action. Fails with <c>FORBIDDEN</c>.
    /// </summary>
    Task<Result> CheckPermissionAsync(
        OwnerActionRequest request,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// For a host call with no matching pipeline action: the author of the script must hold
    /// <paramref name="actionKey"/>. A script without a recorded author passes. Fails with <c>FORBIDDEN</c>.
    /// </summary>
    Task<Result> CheckAuthorMayAsync(
        Guid broadcasterId,
        Guid? authorUserId,
        string actionKey,
        CancellationToken cancellationToken = default
    );
}
