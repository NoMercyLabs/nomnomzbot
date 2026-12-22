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

namespace NomNomzBot.Infrastructure.Stream.AutoShoutout;

/// <summary>Ticks the <see cref="IAutoShoutoutScheduler"/> every 5 seconds (old-bot loop interval).</summary>
public sealed class AutoShoutoutWorker : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

    private readonly IAutoShoutoutScheduler _scheduler;
    private readonly IYouTubeAutoShoutoutScheduler _youTubeScheduler;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AutoShoutoutWorker> _logger;
    private readonly IActiveInstanceGate? _instanceGate;

    public AutoShoutoutWorker(
        IAutoShoutoutScheduler scheduler,
        IYouTubeAutoShoutoutScheduler youTubeScheduler,
        TimeProvider timeProvider,
        ILogger<AutoShoutoutWorker> logger,
        IActiveInstanceGate? instanceGate = null
    )
    {
        _scheduler = scheduler;
        _youTubeScheduler = youTubeScheduler;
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
                _logger.LogError(ex, "Auto shoutout pass failed");
            }
        }
    }

    // A standby colour of a blue/green deploy sends no shoutouts; the active one does.
    internal async Task TickAsync(CancellationToken cancellationToken)
    {
        if (_instanceGate is { IsActiveInstance: false })
            return;

        await _scheduler.ProcessDueAsync(cancellationToken);
        await _youTubeScheduler.ProcessDueAsync(cancellationToken);
    }
}
