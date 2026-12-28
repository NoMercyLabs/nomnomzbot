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
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Sandbox;

/// <summary>
/// The one answer to "may this channel reach this host": a row on the channel's allowed-hosts list that is switched
/// on and not deleted. The host compares without case, as DNS does. This is the list the streamer sees on the
/// dashboard, so every egress path asks it here and nowhere else.
/// </summary>
public static class EgressHostAllowlist
{
    /// <summary>How every refusal ends, so a stored one can be recognized.</summary>
    public const string RefusalEnd = "is not switched on in the approved hosts list.";

    /// <summary>The rows that count: switched on and not deleted, across every channel.</summary>
    public static IQueryable<HttpEgressAllowlist> Listed(IApplicationDbContext db) =>
        db
            .HttpEgressAllowlists.IgnoreQueryFilters()
            .Where(row => row.IsEnabled && row.DeletedAt == null);

    public static async Task<bool> IsHostAllowedAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        string host,
        CancellationToken ct
    ) => await (await ListedForAsync(db, broadcasterId, host, ct)).AnyAsync(ct);

    /// <summary>The id of the row that allows the host, or the refusal every sender records and shows.</summary>
    public static async Task<Result<Guid>> CheckAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        string host,
        CancellationToken ct
    )
    {
        IQueryable<HttpEgressAllowlist> listed = await ListedForAsync(db, broadcasterId, host, ct);
        Guid? rowId = await listed.Select(row => (Guid?)row.Id).FirstOrDefaultAsync(ct);

        return rowId switch
        {
            { } id => Result.Success(id),
            null => Result.Failure<Guid>($"The host '{host}' {RefusalEnd}", "EGRESS_NOT_ALLOWED"),
        };
    }

    // A streamer has one list for all platforms, on the main channel (D1).
    private static async Task<IQueryable<HttpEgressAllowlist>> ListedForAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        string host,
        CancellationToken ct
    )
    {
        Guid mainId = await ConfigOwner.ResolveAsync(db, broadcasterId, ct);
        string wanted = host.ToLowerInvariant();
        return Listed(db).Where(row => row.BroadcasterId == mainId && row.Fqdn.ToLower() == wanted);
    }
}
