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
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Authentication;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Infrastructure.Platform.Auth;

namespace NomNomzBot.Api.Hubs.Access;

/// <summary>
/// Closes the signed-in connections whose login session was revoked, and the act-as connections whose support
/// access ended. The handshake checks both once; an open connection never passes it again.
/// </summary>
public sealed class SessionConnectionSweeper(
    DashboardConnections dashboard,
    AdminConnections admin,
    IServiceScopeFactory scopeFactory
) : IConnectionSweeper
{
    public async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        List<SignedInConnection> connections = [.. dashboard.Snapshot(), .. admin.Snapshot()];
        if (connections.Count == 0)
            return 0;

        using IServiceScope scope = scopeFactory.CreateScope();
        List<SignedInConnection> ended =
        [
            .. await RevokedLoginsAsync(scope.ServiceProvider, connections, cancellationToken),
            .. await EndedSupportAsync(scope.ServiceProvider, connections, cancellationToken),
        ];
        foreach (SignedInConnection connection in ended)
            connection.Context.Abort();
        return ended.Count;
    }

    private static async Task<List<SignedInConnection>> RevokedLoginsAsync(
        IServiceProvider services,
        List<SignedInConnection> connections,
        CancellationToken cancellationToken
    )
    {
        ILookup<Guid, SignedInConnection> bySession = connections
            .Where(connection => !ImpersonationSessionCheck.IsActAsToken(connection.Principal))
            .Select(connection => (SessionId: SessionIdOf(connection), Connection: connection))
            .Where(pair => pair.SessionId is not null)
            .ToLookup(pair => pair.SessionId!.Value, pair => pair.Connection);
        if (bySession.Count == 0)
            return [];

        List<Guid> sessionIds = [.. bySession.Select(group => group.Key)];
        List<Guid> revoked = await services
            .GetRequiredService<IApplicationDbContext>()
            .AuthSessions.IgnoreQueryFilters()
            .Where(session => sessionIds.Contains(session.Id) && session.RevokedAt != null)
            .Select(session => session.Id)
            .ToListAsync(cancellationToken);
        return [.. revoked.SelectMany(sessionId => bySession[sessionId])];
    }

    private static async Task<List<SignedInConnection>> EndedSupportAsync(
        IServiceProvider services,
        List<SignedInConnection> connections,
        CancellationToken cancellationToken
    )
    {
        List<SignedInConnection> ended = [];
        IImpersonationSessionService sessions =
            services.GetRequiredService<IImpersonationSessionService>();
        foreach (SignedInConnection connection in connections)
            if (
                await ImpersonationSessionCheck.IsEndedAsync(
                    connection.Principal,
                    sessions,
                    cancellationToken
                )
            )
                ended.Add(connection);
        return ended;
    }

    private static Guid? SessionIdOf(SignedInConnection connection)
    {
        string? claim = connection.Principal.FindFirstValue(JwtTokenService.SessionClaim);
        if (Guid.TryParse(claim, out Guid sessionId))
            return sessionId;
        return null;
    }
}
