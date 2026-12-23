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
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Obs.Entities;
using NomNomzBot.Infrastructure.Platform.Security;

namespace NomNomzBot.Infrastructure.Platform.Persistence.Interceptors;

/// <summary>Raises <see cref="AccessChangeSignal"/> after a save that touches what an open connection rests on.</summary>
public sealed class AccessChangeInterceptor(AccessChangeSignal signal) : SaveChangesInterceptor
{
    // An empty list means any change of the row counts. Else only a delete or a change of a named property does:
    // a new row of that kind takes no access away, and every first-time chatter adds some.
    private static readonly Dictionary<Type, string[]> Watched = new()
    {
        [typeof(AuthSession)] = [nameof(AuthSession.RevokedAt)],
        [typeof(Channel)] =
        [
            nameof(Channel.Status),
            nameof(Channel.DeletedAt),
            nameof(Channel.OwnerUserId),
            nameof(Channel.IsOnboarded),
        ],
        [typeof(User)] = [nameof(User.IsPlatformPrincipal)],
        [typeof(ChannelMembership)] = [],
        [typeof(ChannelCommunityStanding)] = [nameof(ChannelCommunityStanding.LevelValue)],
        [typeof(PermitGrant)] = [],
        [typeof(ChannelActionOverride)] = [],
        [typeof(NetworkBlock)] = [],
        [typeof(IamPrincipal)] = [],
        [typeof(IamRoleAssignment)] = [],
        [typeof(IamRolePermission)] = [],
        [typeof(ObsConnection)] =
        [
            nameof(ObsConnection.IsEnabled),
            nameof(ObsConnection.BridgeTokenHash),
            nameof(ObsConnection.PreviousBridgeTokenHash),
            nameof(ObsConnection.DeletedAt),
        ],
    };

    private bool _touchesAccess;

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default
    )
    {
        _touchesAccess = eventData.Context?.ChangeTracker.Entries().Any(TouchesAccess) is true;
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default
    )
    {
        if (_touchesAccess)
            signal.Raise();
        return base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    private static bool TouchesAccess(EntityEntry entry)
    {
        if (!Watched.TryGetValue(entry.Metadata.ClrType, out string[]? properties))
            return false;

        return entry.State switch
        {
            EntityState.Deleted => true,
            EntityState.Added => properties.Length == 0,
            EntityState.Modified => properties.Length == 0
                || properties.Any(name => entry.Property(name).IsModified),
            _ => false,
        };
    }
}
