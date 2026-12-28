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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Platform.Entities;

namespace NomNomzBot.Infrastructure.Platform.Eventing;

/// <summary>
/// Claims a piece of work in the <see cref="IdempotencyKey"/> table. The unique index decides a race, so only one
/// caller gets a key, also when two processes ask at the same moment.
/// </summary>
internal static class IdempotencyClaims
{
    /// <summary>A claim on <paramref name="key"/> that is held for <paramref name="kept"/>.</summary>
    public static IdempotencyKey Of(
        string scope,
        string key,
        Guid channel,
        DateTime now,
        TimeSpan kept
    ) =>
        new()
        {
            Scope = scope,
            Key = key,
            BroadcasterId = channel,
            CreatedAt = now,
            ExpiresAt = now + kept,
        };

    /// <summary>Inserts the claim. False when the key is already held; any other failure is rethrown.</summary>
    public static async Task<bool> TryClaimAsync(
        this IApplicationDbContext db,
        IdempotencyKey claim,
        CancellationToken ct
    )
    {
        db.IdempotencyKeys.Add(claim);

        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex)
        {
            // Detach so the failed insert never lingers in this scope's change tracker.
            foreach (EntityEntry entry in ex.Entries)
                entry.State = EntityState.Detached;

            if (!await db.SameKey(claim).AnyAsync(ct))
                throw;
            return false;
        }
    }

    /// <summary>Gives the key back, so the same work can be claimed again.</summary>
    public static Task ReleaseClaimAsync(
        this IApplicationDbContext db,
        IdempotencyKey claim,
        CancellationToken ct
    ) => db.SameKey(claim).ExecuteDeleteAsync(ct);

    private static IQueryable<IdempotencyKey> SameKey(
        this IApplicationDbContext db,
        IdempotencyKey claim
    ) =>
        db.IdempotencyKeys.Where(held =>
            held.Scope == claim.Scope
            && held.Key == claim.Key
            && held.BroadcasterId == claim.BroadcasterId
        );
}
