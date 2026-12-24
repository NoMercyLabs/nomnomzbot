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

using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Contracts.Analytics;

namespace NomNomzBot.Infrastructure.Analytics;

/// <summary>Finds the stream covering an instant from the durable <c>Streams</c> history (analytics.md §1.1).</summary>
public sealed class LiveWindowResolver(IApplicationDbContext db) : ILiveWindowResolver
{
    public async Task<string?> GetCoveringStreamIdAsync(
        Guid broadcasterId,
        DateTime at,
        CancellationToken ct = default
    )
    {
        List<StreamSpan> streams = await StreamSpan.LoadAsync(db, broadcasterId, ct);
        return streams.FindLast(stream => stream.Start <= at && stream.End >= at)?.Id;
    }
}
