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

using NomNomzBot.Domain.Identity.Entities;

namespace NomNomzBot.Domain.Identity;

/// <summary>The one definition of a permit that still counts.</summary>
public static class LivePermits
{
    /// <summary>The permits that nobody took back or deleted and that did not end before <paramref name="nowUtc"/>.</summary>
    public static IQueryable<PermitGrant> LiveAt(
        this IQueryable<PermitGrant> permits,
        DateTime nowUtc
    ) =>
        permits.Where(permit =>
            permit.RevokedAt == null
            && permit.DeletedAt == null
            && (permit.ExpiresAt == null || permit.ExpiresAt > nowUtc)
        );
}
