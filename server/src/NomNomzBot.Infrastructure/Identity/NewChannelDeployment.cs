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
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Platform.Deployment;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The deployment mode a NEW channel is stored with: the mode of this install. An install that ever gave a channel
/// a plan or a gift hosts other people, whatever its detected mode says, so its new channels stay hosted ones.
/// Existing channels are never changed here.
/// </summary>
internal static class NewChannelDeployment
{
    public static async Task<string> ModeForNewChannelAsync(
        this IApplicationDbContext db,
        DeploymentMode install,
        CancellationToken ct
    )
    {
        if (install == DeploymentMode.Saas || await GivesPlansAsync(db, ct))
            return AuthEnums.DeploymentMode.Saas;

        return DeploymentModeKeys.KeyOf(install);
    }

    private static async Task<bool> GivesPlansAsync(
        IApplicationDbContext db,
        CancellationToken ct
    ) =>
        await db.Subscriptions.IgnoreQueryFilters().AnyAsync(ct)
        || await db.EntitlementGrants.IgnoreQueryFilters().AnyAsync(ct);
}
