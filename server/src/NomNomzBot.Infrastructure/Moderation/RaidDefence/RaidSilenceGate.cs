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
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Moderation.RaidDefence;

/// <inheritdoc cref="IRaidSilenceGate" />
public sealed class RaidSilenceGate(AppDbContext db) : IRaidSilenceGate
{
    public Task<bool> IsSilencedAsync(
        Guid broadcasterId,
        string platformUserId,
        CancellationToken ct = default
    ) =>
        db
            .RaidWaves.AsNoTracking()
            .Where(w => w.BroadcasterId == broadcasterId)
            .SelectMany(w => w.Members)
            .AnyAsync(m => m.PlatformUserId == platformUserId && m.ReleasedAt == null, ct);
}
