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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Infrastructure.Economy;

namespace NomNomzBot.Infrastructure.BackgroundServices;

/// <summary>
/// How many saved games have no win chance: <see cref="Fillable"/> have a catalog default to receive;
/// <see cref="LeftEmpty"/> names the game types that have none by design (they never use the chance).
/// </summary>
public sealed record GameWinChanceBackfillResult(int Fillable, IReadOnlyList<string> LeftEmpty);

/// <summary>
/// Startup one-shot: a game saved before the catalog default was stored holds no win chance, and a play
/// reads that as 0, so every play lost. This logs the count first (read-only), then gives each such row
/// the catalog chance of its game type. A chance a streamer set is never touched, so a second run finds
/// nothing left to fill. One instance holds the lease during a blue/green overlap.
/// </summary>
public sealed class GameWinChanceBackfillService(
    IServiceScopeFactory scopeFactory,
    IRunOnceGuard runOnceGuard,
    ILogger<GameWinChanceBackfillService> logger
) : BackgroundService
{
    internal const string LeaseResourceName = "game-win-chance-backfill";
    private static readonly TimeSpan LeaseTtl = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using IAsyncDisposable? lease = await runOnceGuard.TryAcquireAsync(
                LeaseResourceName,
                LeaseTtl,
                stoppingToken
            );
            if (lease is null)
            {
                logger.LogInformation(
                    "Game win chance backfill: another instance holds the lease."
                );
                return;
            }

            await RunOnceAsync(stoppingToken);
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Game win chance backfill failed.");
        }
    }

    /// <summary>Reports the count, then fills every row that has a catalog default.</summary>
    internal async Task<GameWinChanceBackfillResult> RunOnceAsync(CancellationToken ct)
    {
        using IServiceScope scope = scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        List<GameConfig> empty = await LoadEmptyAsync(db, ct);
        GameWinChanceBackfillResult count = Summarize(empty);
        logger.LogInformation(
            "Game win chance backfill: {Fillable} saved game(s) to fill; left empty by design: {LeftEmpty}.",
            count.Fillable,
            count.LeftEmpty
        );

        foreach (GameConfig game in empty)
            game.WinChancePercent =
                GameService.CatalogWinChance(game.GameType) ?? game.WinChancePercent;

        if (count.Fillable > 0)
            await db.SaveChangesAsync(ct);

        return count;
    }

    /// <summary>The read-only count: nothing is written.</summary>
    internal async Task<GameWinChanceBackfillResult> CountAsync(CancellationToken ct)
    {
        using IServiceScope scope = scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        return Summarize(await LoadEmptyAsync(db, ct));
    }

    // The sweep has no ambient tenant, so it reads every channel's rows; soft-deleted rows stay out.
    private static Task<List<GameConfig>> LoadEmptyAsync(
        IApplicationDbContext db,
        CancellationToken ct
    ) =>
        db
            .GameConfigs.IgnoreQueryFilters()
            .Where(g => g.WinChancePercent == null && g.DeletedAt == null)
            .ToListAsync(ct);

    private static GameWinChanceBackfillResult Summarize(List<GameConfig> empty) =>
        new(
            empty.Count(g => GameService.CatalogWinChance(g.GameType) is not null),
            [
                .. empty
                    .Where(g => GameService.CatalogWinChance(g.GameType) is null)
                    .Select(g => g.GameType)
                    .Distinct()
                    .Order(),
            ]
        );
}
