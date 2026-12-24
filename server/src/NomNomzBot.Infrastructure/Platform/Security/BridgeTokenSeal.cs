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
using NomNomzBot.Domain.Platform;
using NomNomzBot.Infrastructure.AutomationApi;

namespace NomNomzBot.Infrastructure.Platform.Security;

/// <summary>
/// Mints and hashes the OBS and VTS bridge token. A rotate keeps the old hash working for
/// <see cref="RotationGrace"/>, so a source that still holds the old address is not cut off mid-stream.
/// </summary>
public static class BridgeTokenSeal
{
    public static readonly TimeSpan RotationGrace = TimeSpan.FromMinutes(15);

    public static string Hash(string token) => AutomationApiTokenService.HashSecret(token);

    /// <summary>
    /// Stores the hash of a new token on <paramref name="holder"/> and returns the token, which is never stored.
    /// The current one, if any, stays valid for the grace.
    /// </summary>
    public static string Issue(IBridgeTokenHolder holder, DateTime now)
    {
        if (holder.BridgeTokenHash is not null)
        {
            holder.PreviousBridgeTokenHash = holder.BridgeTokenHash;
            holder.PreviousBridgeTokenExpiresAt = now + RotationGrace;
        }

        string token = Guid.NewGuid().ToString();
        holder.BridgeToken = null;
        holder.BridgeTokenHash = Hash(token);
        return token;
    }

    /// <summary>Forgets the current and the previous token at once, without a grace.</summary>
    public static void Clear(IBridgeTokenHolder holder)
    {
        holder.BridgeToken = null;
        holder.BridgeTokenHash = null;
        holder.PreviousBridgeTokenHash = null;
        holder.PreviousBridgeTokenExpiresAt = null;
    }

    /// <summary>Loads every row with a plain token and fixes its hash; returns whether any row changed.</summary>
    public static async Task<bool> BackfillAsync<T>(IQueryable<T> rows, CancellationToken ct)
        where T : class, IBridgeTokenHolder
    {
        List<T> holders = await rows.Where(holder => holder.BridgeToken != null).ToListAsync(ct);
        return holders.Count(Backfill) > 0;
    }

    private static bool Backfill(IBridgeTokenHolder holder)
    {
        if (holder.BridgeToken is null)
            return false;

        string hash = Hash(holder.BridgeToken);
        if (holder.BridgeTokenHash == hash)
            return false;

        holder.BridgeTokenHash = hash;
        return true;
    }
}
