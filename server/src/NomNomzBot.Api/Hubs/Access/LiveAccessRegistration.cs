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

using Microsoft.Extensions.DependencyInjection.Extensions;
using NomNomzBot.Infrastructure.Platform.Security;

namespace NomNomzBot.Api.Hubs.Access;

/// <summary>The connection registries, their sweepers and the loop that runs them.</summary>
public static class LiveAccessRegistration
{
    public static IServiceCollection AddLiveAccessSweeps(this IServiceCollection services)
    {
        services.TryAddSingleton<AccessChangeSignal>();
        services.AddSingleton<DashboardConnections>();
        services.AddSingleton<AdminConnections>();
        services.AddSingleton<ObsBridgeConnections>();
        services.AddSingleton<IConnectionSweeper, SessionConnectionSweeper>();
        services.AddSingleton<IConnectionSweeper, DashboardAccessSweeper>();
        services.AddSingleton<IConnectionSweeper, AdminAccessSweeper>();
        services.AddSingleton<IConnectionSweeper, ObsBridgeSweeper>();
        services.AddScoped<IDashboardReadAccess, DashboardReadAccess>();
        services.AddHostedService<ConnectionSweepService>();
        return services;
    }
}
