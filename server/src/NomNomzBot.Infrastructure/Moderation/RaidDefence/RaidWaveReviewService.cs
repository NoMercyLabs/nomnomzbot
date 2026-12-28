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
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Moderation.RaidDefence;

/// <inheritdoc cref="IRaidWaveReviewService" />
public sealed class RaidWaveReviewService(AppDbContext db, TimeProvider clock)
    : IRaidWaveReviewService
{
    public async Task<List<RaidWaveReviewDto>> ListAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        List<RaidWave> waves = await db
            .RaidWaves.ForReview(broadcasterId, clock.GetUtcNow().UtcDateTime)
            .Include(wave => wave.Members)
            .ToListAsync(ct);
        return waves.Select(ToReview).ToList();
    }

    private static RaidWaveReviewDto ToReview(RaidWave wave)
    {
        bool watchOnly = wave.Members.All(member => member.ReleasedAt is not null);
        List<RaidWaveAccountDto> accounts = wave
            .Members.Where(member => watchOnly || member.ReleasedAt is null)
            .OrderBy(member => member.SilencedAt)
            .ThenBy(member => member.Login, StringComparer.Ordinal)
            .Select(member => new RaidWaveAccountDto(
                member.PlatformUserId,
                member.Login,
                member.Sample,
                member.SilencedAt
            ))
            .ToList();
        return new(wave.Id, wave.Provider, wave.OpenedAt, watchOnly, accounts);
    }
}
