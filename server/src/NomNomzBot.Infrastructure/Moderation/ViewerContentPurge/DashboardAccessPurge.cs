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

namespace NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;

/// <summary>
/// Takes the banned viewer's management role (editor or moderator) in this channel away. The role resolver
/// reads the membership rows on every request, so the access ends at once. The channel owner is never removed.
/// A ban only: a timeout ends by itself and keeps the role.
/// </summary>
public sealed class DashboardAccessPurge(IApplicationDbContext db, IMembershipService membership)
    : IViewerContentPurge
{
    public string Place => "dashboard-access";

    public bool AppliesToTimeout => false;

    public async Task<int> PurgeAsync(PurgedViewer viewer, CancellationToken ct = default)
    {
        List<Guid> userIds = await db
            .UserIdentities.Where(i =>
                i.Provider == viewer.Provider && i.ProviderUserId == viewer.UserId
            )
            .Select(i => i.UserId)
            .ToListAsync(ct);

        int removed = 0;
        foreach (Guid userId in userIds)
        {
            bool hasRole = await db.ChannelMemberships.AnyAsync(
                m => m.BroadcasterId == viewer.BroadcasterId && m.UserId == userId,
                ct
            );
            if (!hasRole)
                continue;

            Result result = await membership.RemoveManagementRoleAsync(
                viewer.BroadcasterId,
                userId,
                null,
                ct
            );
            if (result.IsSuccess)
                removed++;
        }
        return removed;
    }
}
