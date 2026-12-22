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

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Moderation.Services;

namespace NomNomzBot.Infrastructure.Moderation.RaidDefence;

/// <summary>Closes raid waves that went quiet. Restrictions stay until a person releases them.</summary>
public sealed class RaidWaveSweepWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<RaidWaveSweepWorker> logger,
    IActiveInstanceGate? instanceGate = null
) : BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer timer = new(Every);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await SweepOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Raid wave sweep failed");
            }
        }
    }

    // A standby colour of a blue/green deploy closes no waves; the active one does.
    internal async Task SweepOnceAsync(CancellationToken cancellationToken)
    {
        if (instanceGate is { IsActiveInstance: false })
            return;

        using IServiceScope scope = scopeFactory.CreateScope();
        await scope
            .ServiceProvider.GetRequiredService<IRaidDefenceService>()
            .CloseQuietWavesAsync(cancellationToken);
    }
}
