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
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The channels a person works in without owning them. The channel list and the arrival both read this, so
/// they name the same channels. It follows the role resolver: a management role, a permitted role or a permit
/// for a management action opens the dashboard. A permit for a viewer action, such as a song request, does not.
/// </summary>
internal static class HelpedChannels
{
    /// <summary>The role shown for a person who holds permits for single actions and no management role.</summary>
    public const string PermitOnlyRole = "permit";

    /// <summary>
    /// Each helped channel with the person's highest role there, in lower case. The channels are other tenants
    /// than the one of the request, so every read looks past the tenant filter.
    /// </summary>
    public static async Task<IReadOnlyDictionary<Guid, string>> HelpedChannelRolesAsync(
        this IApplicationDbContext db,
        Guid userId,
        DateTime nowUtc,
        CancellationToken cancellationToken
    )
    {
        List<ChannelMembership> memberships = await db
            .ChannelMemberships.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(membership => membership.UserId == userId && membership.DeletedAt == null)
            .ToListAsync(cancellationToken);
        List<PermitGrant> permits = await DashboardPermitsAsync(
            db,
            userId,
            nowUtc,
            cancellationToken
        );
        List<Guid> ownChannelIds = await db
            .Channels.IgnoreQueryFilters()
            .Where(channel => channel.OwnerUserId == userId)
            .Select(channel => channel.Id)
            .ToListAsync(cancellationToken);

        Dictionary<Guid, ManagementRole?> roles = memberships.ToDictionary(
            membership => membership.BroadcasterId,
            membership => (ManagementRole?)membership.ManagementRole.WithoutOwnership()
        );
        foreach (PermitGrant permit in permits)
            roles[permit.BroadcasterId] = Highest(
                roles.GetValueOrDefault(permit.BroadcasterId),
                permit.GrantedRole
            );
        foreach (Guid ownChannelId in ownChannelIds)
            roles.Remove(ownChannelId);

        return roles.ToDictionary(
            role => role.Key,
            role => role.Value?.ToString().ToLowerInvariant() ?? PermitOnlyRole
        );
    }

    private static async Task<List<PermitGrant>> DashboardPermitsAsync(
        IApplicationDbContext db,
        Guid userId,
        DateTime nowUtc,
        CancellationToken cancellationToken
    )
    {
        List<PermitGrant> permits = await db
            .PermitGrants.IgnoreQueryFilters()
            .AsNoTracking()
            .LiveAt(nowUtc)
            .Where(permit =>
                permit.UserId == userId
                && (
                    permit.GrantType == PermitGrantType.Role
                    || db.ActionDefinitions.Any(action =>
                        action.Id == permit.ActionDefinitionId
                        && action.Plane == AuthPlane.Management
                    )
                )
            )
            .ToListAsync(cancellationToken);

        // The resolver gives nothing for a permitted role that nobody can be given.
        return
        [
            .. permits.Where(permit =>
                permit.GrantType == PermitGrantType.Capability
                || permit.GrantedRole?.IsGrantable() == true
            ),
        ];
    }

    private static ManagementRole? Highest(ManagementRole? held, ManagementRole? permitted) =>
        ((permitted?.ToLevel() ?? 0) > (held?.ToLevel() ?? 0)) switch
        {
            true => permitted,
            false => held,
        };
}
