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
using NomNomzBot.Application.Abstractions.Content;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Platform;
using NomNomzBot.Domain.Platform.Entities;

namespace NomNomzBot.Infrastructure.Content.Platform;

/// <summary>
/// Defines every client-visible feature flag, off, so the operator finds it on the Feature flags page.
/// </summary>
public sealed class ClientFlagSeeder : ISeeder
{
    private readonly IApplicationDbContext _db;

    public ClientFlagSeeder(IApplicationDbContext db) => _db = db;

    public int Order => 10;

    public async Task SeedAsync(CancellationToken ct = default)
    {
        // A removed flag counts as present, so the removal holds across restarts.
        List<string> present = await _db
            .FeatureFlags.IgnoreQueryFilters()
            .Select(f => f.Key)
            .ToListAsync(ct);

        foreach (string key in ClientVisibleFlags.Keys.Except(present, StringComparer.Ordinal))
            _db.FeatureFlags.Add(Off(key));
    }

    // Full rollout with the global toggle off: the toggle alone then means what it says.
    private static FeatureFlag Off(string key) =>
        new()
        {
            Key = key,
            IsEnabledGlobally = false,
            RolloutPercentage = 100,
        };
}
