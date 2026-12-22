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
using NomNomzBot.Application.Contracts.Twitch.WebApi;

namespace NomNomzBot.Infrastructure.Twitch.WebApi;

/// <summary>
/// Once a minute, runs the read-only probe of every broken web-API capability whose re-check time has come.
/// A passing probe sets it back to working, which brings the feature back in the dashboard by itself.
/// </summary>
public sealed class TwitchWebRecheckService(IServiceScopeFactory scopes, TimeProvider clock)
    : BackgroundService
{
    public static readonly TimeSpan Tick = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer timer = new(Tick, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
            await RecheckDueAsync(stoppingToken);
    }

    public async Task RecheckDueAsync(CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        ITwitchWebCapabilityHealth health =
            scope.ServiceProvider.GetRequiredService<ITwitchWebCapabilityHealth>();
        ITwitchWebApiGateway gateway =
            scope.ServiceProvider.GetRequiredService<ITwitchWebApiGateway>();

        IReadOnlyList<TwitchWebDueCheck> due = await health.ListDueChecksAsync(cancellationToken);
        foreach (TwitchWebDueCheck check in due)
            await gateway.ProbeAsync(check.BroadcasterId, check.Capability, cancellationToken);
    }
}
