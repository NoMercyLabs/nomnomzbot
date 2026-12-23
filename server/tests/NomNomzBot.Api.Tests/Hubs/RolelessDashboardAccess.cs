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

using NomNomzBot.Api.Hubs.Access;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Identity.Services;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// The real dashboard access rule for a caller who holds no role and no permit, so only the read rights the
/// test grants on <see cref="IActionAuthorizationService"/> let them in.
/// </summary>
internal static class RolelessDashboardAccess
{
    public static IDashboardReadAccess Over(
        IChannelAccessService access,
        IActionAuthorizationService authorization
    )
    {
        IRoleResolver roles = Substitute.For<IRoleResolver>();
        roles
            .IsNetworkBlockedAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(false));
        roles
            .ResolveAccessAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call =>
                Result.Success(
                    new ResolvedAccessDto(
                        call.ArgAt<Guid>(0),
                        call.ArgAt<Guid>(1),
                        EffectiveLevel: "Everyone",
                        CommunityStanding: "Everyone",
                        CommunityLevel: "Everyone",
                        ManagementRole: null,
                        ManagementLevel: "0",
                        PermitRole: null,
                        PermitCapabilities: [],
                        WinningSource: "community",
                        HeldActionKeys: []
                    )
                )
            );
        return new DashboardReadAccess(
            access,
            authorization,
            roles,
            Substitute.For<IApplicationDbContext>()
        );
    }
}
