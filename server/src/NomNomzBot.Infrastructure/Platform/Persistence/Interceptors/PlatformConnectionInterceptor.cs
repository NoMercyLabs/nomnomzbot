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
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Platform.Persistence.Interceptors;

/// <summary>
/// Runs <see cref="ChannelConnectionWriter"/> inside every save that adds a channel or changes a column its
/// platform connection holds too, so both go in one save. Any other save reads nothing extra.
/// </summary>
public sealed class PlatformConnectionInterceptor(TimeProvider clock) : SaveChangesInterceptor
{
    /// <summary>The channel columns that a connection depends on.</summary>
    internal static readonly HashSet<string> Watched =
    [
        .. ChannelConnectionWriter.CopiedColumns,
        nameof(Channel.Name),
        nameof(Channel.IsOnboarded),
        nameof(Channel.OwnerUserId),
    ];

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default
    )
    {
        if (eventData.Context is { } db)
        {
            HashSet<Guid> owners = [];
            foreach (
                EntityEntry<Channel> entry in db.ChangeTracker.Entries<Channel>().Where(Touches)
            )
            {
                owners.Add(entry.Entity.OwnerUserId);
                owners.Add(entry.Property(channel => channel.OwnerUserId).OriginalValue);
            }
            if (owners.Count > 0)
                await ChannelConnectionWriter.SyncAsync(
                    db,
                    owners,
                    clock.GetUtcNow().UtcDateTime,
                    cancellationToken
                );
        }
        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private static bool Touches(EntityEntry<Channel> entry) =>
        entry.State switch
        {
            EntityState.Added or EntityState.Deleted => true,
            EntityState.Modified => entry.Properties.Any(property =>
                property.IsModified && Watched.Contains(property.Metadata.Name)
            ),
            _ => false,
        };
}
