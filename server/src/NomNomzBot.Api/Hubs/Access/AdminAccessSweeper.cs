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

using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Hubs.Clients;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Identity;

namespace NomNomzBot.Api.Hubs.Access;

/// <summary>
/// Closes the admin connections whose platform admin access ended, and moves one that lost the analytics right.
/// The policy is asked again only when a row it rests on changed, so the audit log gets no line per sweep.
/// </summary>
public sealed class AdminAccessSweeper(
    AdminConnections connections,
    IHubContext<AdminHub, IAdminClient> hub,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider
) : IConnectionSweeper
{
    public async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        List<(SignedInConnection Connection, Guid UserId)> open =
        [
            .. connections
                .Snapshot()
                .Select(connection => (connection, UserIdOf(connection) ?? Guid.Empty)),
        ];
        if (open.Count == 0)
            return 0;

        List<AccessMark> marks = await LoadMarksAsync(
            [.. open.Select(entry => entry.UserId).Distinct()],
            cancellationToken
        );
        int ended = 0;
        foreach ((SignedInConnection connection, Guid userId) in open)
        {
            List<AccessMark> own = [.. marks.Where(mark => mark.UserId == userId)];
            string fingerprint = AccessMark.Fingerprint(own);
            if (fingerprint == connection.CheckedMarks)
                continue;

            bool marked = own.Any(mark => mark is { Source: 1, Level: 1 });
            if (marked && await RecheckAsync(connection, cancellationToken))
                connection.CheckedMarks = fingerprint;
            else
            {
                connection.Context.Abort();
                ended++;
            }
        }
        return ended;
    }

    private static Guid? UserIdOf(SignedInConnection connection)
    {
        string? caller =
            connection.Context.UserIdentifier ?? connection.Principal.FindFirstValue("sub");
        if (Guid.TryParse(caller, out Guid userId))
            return userId;
        return null;
    }

    private async Task<List<AccessMark>> LoadMarksAsync(
        List<Guid> users,
        CancellationToken cancellationToken
    )
    {
        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        using IServiceScope scope = scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        return await Marks(db, users, now).ToListAsync(cancellationToken);
    }

    /// <summary>
    /// No mark names a channel: PostgreSQL reads a constant id in the first two parts of a UNION as text, and
    /// then every sweep fails.
    /// </summary>
    internal static IQueryable<AccessMark> Marks(
        IApplicationDbContext db,
        List<Guid> users,
        DateTime now
    )
    {
        IQueryable<AccessMark> accounts = db
            .Users.Where(row => users.Contains(row.Id))
            .Select(row => new AccessMark
            {
                Source = 1,
                UserId = row.Id,
                RowId = row.Id,
                Level = row.IsPlatformPrincipal ? 1 : 0,
            });
        IQueryable<AccessMark> principals = db
            .IamPrincipals.Where(row =>
                row.DeletedAt == null
                && row.IsActive
                && (row.ExpiresAt == null || row.ExpiresAt > now)
                && row.UserId != null
                && users.Contains(row.UserId.Value)
            )
            .Select(row => new AccessMark
            {
                Source = 2,
                UserId = row.UserId!.Value,
                RowId = row.Id,
                Level = 0,
            });
        IQueryable<AccessMark> assignments =
            from assignment in db.IamRoleAssignments
            join principal in db.IamPrincipals on assignment.PrincipalId equals principal.Id
            where
                assignment.RevokedAt == null
                && (assignment.ExpiresAt == null || assignment.ExpiresAt > now)
                && principal.UserId != null
                && users.Contains(principal.UserId.Value)
            select new AccessMark
            {
                Source = 3,
                UserId = principal.UserId!.Value,
                RowId = assignment.Id,
                Level = 0,
            };
        IQueryable<AccessMark> permissions =
            from permission in db.IamRolePermissions
            join assignment in db.IamRoleAssignments on permission.RoleId equals assignment.RoleId
            join principal in db.IamPrincipals on assignment.PrincipalId equals principal.Id
            where
                assignment.RevokedAt == null
                && principal.UserId != null
                && users.Contains(principal.UserId.Value)
            select new AccessMark
            {
                Source = 4,
                UserId = principal.UserId!.Value,
                RowId = permission.Id,
                Level = 0,
            };

        return accounts
            .Concat(principals)
            .Concat(assignments)
            .Concat(permissions)
            .IgnoreQueryFilters();
    }

    /// <summary>The handshake's policy again; true while it still holds.</summary>
    private async Task<bool> RecheckAsync(
        SignedInConnection connection,
        CancellationToken cancellationToken
    )
    {
        using IServiceScope scope = scopeFactory.CreateScope();
        ConnectionScope.ActAs(scope.ServiceProvider, connection);
        IAuthorizationService authorization =
            scope.ServiceProvider.GetRequiredService<IAuthorizationService>();

        AuthorizationResult manage = await authorization.AuthorizeAsync(
            connection.Principal,
            resource: null,
            IamPermissionKeys.IamManage
        );
        if (!manage.Succeeded)
            return false;

        AuthorizationResult analytics = await authorization.AuthorizeAsync(
            connection.Principal,
            resource: null,
            IamPermissionKeys.PlatformAnalyticsRead
        );
        string connectionId = connection.Context.ConnectionId;
        await hub.Groups.RemoveFromGroupAsync(
            connectionId,
            AdminHub.GroupFor(!analytics.Succeeded),
            cancellationToken
        );
        await hub.Groups.AddToGroupAsync(
            connectionId,
            AdminHub.GroupFor(analytics.Succeeded),
            cancellationToken
        );
        return true;
    }
}
