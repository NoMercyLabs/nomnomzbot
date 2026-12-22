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

/// <summary>Ticks the <see cref="IAdBreakEndScheduler"/> every 5 seconds, the same cadence as the auto shoutout loop.</summary>
public sealed class AdBreakEndWorker : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

    private readonly IAdBreakEndScheduler _scheduler;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AdBreakEndWorker> _logger;
    private readonly IActiveInstanceGate? _instanceGate;

    public AdBreakEndWorker(
        IAdBreakEndScheduler scheduler,
        TimeProvider timeProvider,
        ILogger<AdBreakEndWorker> logger,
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
                _logger.LogError(ex, "Ad break end pass failed");
            }
        }
    }

    // A standby colour of a blue/green deploy does not end ad breaks; the active one does.
    internal async Task TickAsync(CancellationToken cancellationToken)
    {
        if (_instanceGate is { IsActiveInstance: false })
            return;

        await _scheduler.ProcessDueAsync(cancellationToken);
    }
}
