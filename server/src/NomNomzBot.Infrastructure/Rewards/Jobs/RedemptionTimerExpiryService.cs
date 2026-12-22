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
using NomNomzBot.Application.Rewards.Services;

namespace NomNomzBot.Infrastructure.Rewards.Jobs;

/// <summary>
/// Finishes expired redemption countdowns: every tick, timers whose clock-derived remaining time has
/// reached zero complete and their redemptions are fulfilled on Twitch (via
/// <see cref="IRedemptionTimerService.CompleteDueAsync"/>). The countdown itself never ticks in the
/// database — remaining time is clock math — so this only exists to fire the completion side effects
/// close to the moment they're due.
/// </summary>
public sealed class RedemptionTimerExpiryService : BackgroundService
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(2);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _clock;
    private readonly ILogger<RedemptionTimerExpiryService> _logger;
    private readonly IActiveInstanceGate? _instanceGate;

    public RedemptionTimerExpiryService(
        IServiceScopeFactory scopeFactory,
        TimeProvider clock,
        ILogger<RedemptionTimerExpiryService> logger,
        IActiveInstanceGate? instanceGate = null
    )
    {
        _scopeFactory = scopeFactory;
        _clock = clock;
        _logger = logger;
        _instanceGate = instanceGate;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("RedemptionTimerExpiryService started");
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                try
                {
                    await TickAsync(stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    // The delay MUST still run on a throwing tick — otherwise a persistent failure spins the
                    // loop hot with zero backoff, hammering whatever just failed.
                    _logger.LogError(ex, "Redemption timer expiry tick failed");
                }

                await Task.Delay(TickInterval, _clock, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    // Internal so tests can drive a single deterministic tick (InternalsVisibleTo is wired).
    internal async Task TickAsync(CancellationToken ct)
    {
        // A standby colour of a blue/green deploy fulfils nothing; the active one does.
        if (_instanceGate is { IsActiveInstance: false })
            return;

        using IServiceScope scope = _scopeFactory.CreateScope();
        IRedemptionTimerService timers =
            scope.ServiceProvider.GetRequiredService<IRedemptionTimerService>();
        int completed = await timers.CompleteDueAsync(ct);
        if (completed > 0)
            _logger.LogInformation("Completed {Count} due redemption timer(s)", completed);
    }
}
