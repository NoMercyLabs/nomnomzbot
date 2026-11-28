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

using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Commands.ValueObjects;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>
/// May the signed-in caller bind this target? With no signed-in caller only what a moderator may do passes.
/// </summary>
public sealed class BindingAccess(IActionPermissionGuard guard, ICurrentUserService currentUser)
{
    public Task<Result> CheckAsync(
        Guid broadcasterId,
        BindingTarget target,
        CancellationToken ct = default
    ) =>
        guard.CheckTargetAsync(
            broadcasterId,
            Guid.TryParse(currentUser.UserId, out Guid userId) ? userId : null,
            target,
            ct
        );
}
