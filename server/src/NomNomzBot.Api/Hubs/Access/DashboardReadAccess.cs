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

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Api.Hubs.Access;

/// <summary>
/// Access to a channel's dashboard is a management role (held, permitted or acted as), a permitted management
/// action, or the read right of one event class. A network block ends all of them.
/// </summary>
public sealed class DashboardReadAccess(
    IChannelAccessService channelAccess,
    IActionAuthorizationService authorization,
    IRoleResolver roles,
    IApplicationDbContext db
) : IDashboardReadAccess
{
    public async Task<IReadOnlyList<string>?> AdmitAsync(
        Guid userId,
        Guid channelId,
        IReadOnlyList<string> requestedClasses,
        CancellationToken cancellationToken = default
    )
    {
        if (
            !await channelAccess.CanResolveTenantAsync(
                userId.ToString(),
                channelId.ToString(),
                cancellationToken
            )
        )
            return null;

        Result<bool> blocked = await roles.IsNetworkBlockedAsync(userId, cancellationToken);
        if (blocked is { IsSuccess: true, Value: true })
            return null;

        List<string> granted = [];
        foreach (string eventClass in requestedClasses)
            if (await MayReadAsync(userId, channelId, eventClass, cancellationToken))
                granted.Add(eventClass);

        if (granted.Count > 0 || await HoldsAccessAsync(userId, channelId, cancellationToken))
            return granted;

        foreach (string eventClass in DashboardEventClasses.All.Except(requestedClasses))
            if (await MayReadAsync(userId, channelId, eventClass, cancellationToken))
                return granted;

        return null;
    }

    private async Task<bool> MayReadAsync(
        Guid userId,
        Guid channelId,
        string eventClass,
        CancellationToken cancellationToken
    ) =>
        await authorization.AuthorizeActionAsync(
            userId,
            channelId,
            DashboardEventClasses.ReadActionFor(eventClass),
            cancellationToken
        )
            is { IsSuccess: true, Value: true };

    private async Task<bool> HoldsAccessAsync(
        Guid userId,
        Guid channelId,
        CancellationToken cancellationToken
    )
    {
        Result<ResolvedAccessDto> resolved = await roles.ResolveAccessAsync(
            userId,
            channelId,
            cancellationToken
        );
        if (resolved.IsFailure)
            return false;

        ResolvedAccessDto access = resolved.Value;
        if (access.ManagementRole is not null || access.PermitRole is not null)
            return true;

        if (access.PermitCapabilities.Count == 0)
            return false;

        return await db.ActionDefinitions.AnyAsync(
            action =>
                action.Plane == AuthPlane.Management
                && access.PermitCapabilities.Contains(action.ActionKey),
            cancellationToken
        );
    }
}
