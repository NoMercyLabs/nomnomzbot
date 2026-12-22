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

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Interfaces;

namespace NomNomzBot.Infrastructure.Stream.AdBreak;

/// <summary>Ticks the <see cref="IAdSchedulerService"/> every 15 seconds; the service reads Helix only every 30 seconds per channel.</summary>
public sealed class AdSchedulerWorker : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(15);

    private readonly IAdSchedulerService _scheduler;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AdSchedulerWorker> _logger;
    private readonly IActiveInstanceGate? _instanceGate;

    public AdSchedulerWorker(
        IAdSchedulerService scheduler,
        TimeProvider timeProvider,
        ILogger<AdSchedulerWorker> logger,
        IActiveInstanceGate? instanceGate = null
    )
    {
        _scheduler = scheduler;
        _timeProvider = timeProvider;
        _logger = logger;
        _instanceGate = instanceGate;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer timer = new(PollInterval, _timeProvider);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await TickAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ad scheduler pass failed");
            }
        }
    }

    // A standby colour of a blue/green deploy does not run ads; the active one does.
    internal async Task TickAsync(CancellationToken cancellationToken)
    {
        if (_instanceGate is { IsActiveInstance: false })
            return;

        await _scheduler.ProcessAsync(cancellationToken);
    }
}
