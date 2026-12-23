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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Identity.Jobs;

/// <summary>
/// Keeps each channel's Twitch-sourced management roles fresh AFTER onboarding (roles-permissions §4). The
/// onboarding seed reconciles once at onboard time; without this, a channel editor a broadcaster adds later (the
/// grant that lets a mod actually edit stream title — Twitch mods cannot, only editors/broadcasters can) would
/// never be picked up until a re-onboard. On a fixed cadence it re-reads each enabled, onboarded channel's
/// moderators + editors and reconciles its <c>ChannelMemberships</c>, prune-safe: a source whose Twitch read
/// fails is not pruned, so a transient error never wipes roles. Reads run on each channel's own broadcaster
/// token (Get Moderators / Get Channel Editors), so no platform-bot readiness gate is needed. Auto-discovered by
/// <c>AddHostedWorkers</c>.
/// </summary>
public sealed class ManagementRoleReconcileService : BackgroundService
{
    // Management roles change rarely; a 10-minute cadence honours a freshly-added editor promptly without
    // hammering Helix (two reads per channel per tick).
    private static readonly TimeSpan ReconcileInterval = TimeSpan.FromMinutes(10);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ManagementRoleReconcileService> _logger;
    private readonly IActiveInstanceGate? _instanceGate;

    public ManagementRoleReconcileService(
        IServiceScopeFactory scopeFactory,
        ILogger<ManagementRoleReconcileService> logger,
        IActiveInstanceGate? instanceGate = null
    )
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _instanceGate = instanceGate;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // First tick after one interval — the onboarding seed already covers the initial reconcile, so there is
        // no need to race it on boot.
        using PeriodicTimer timer = new(ReconcileInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await TickAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(
                    ex,
                    "Management-role reconcile: tick failed; retrying next interval."
                );
            }
        }
    }

    // A standby colour of a blue/green deploy reads no Twitch lists; the active one does.
    internal async Task TickAsync(CancellationToken ct)
    {
        if (_instanceGate is { IsActiveInstance: false })
            return;

        await ReconcileAllAsync(ct);
    }

    private async Task ReconcileAllAsync(CancellationToken ct)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        ITwitchManagementSnapshotBuilder snapshotBuilder =
            scope.ServiceProvider.GetRequiredService<ITwitchManagementSnapshotBuilder>();
        IMembershipService memberships =
            scope.ServiceProvider.GetRequiredService<IMembershipService>();

        List<Guid> channels = await db
            .Channels.Where(c =>
                c.Provider == AuthEnums.Platform.Twitch && c.Enabled && c.IsOnboarded
            )
            .Select(c => c.Id)
            .ToListAsync(ct);

        foreach (Guid broadcasterId in channels)
        {
            try
            {
                ManagementSnapshot snapshot = await snapshotBuilder.BuildAsync(broadcasterId, ct);

                // Nothing readable this run (both moderator + editor reads failed) — skip rather than reconcile
                // against an empty, non-authoritative snapshot.
                if (snapshot.AuthoritativeSources.Count == 0)
                    continue;

                Result result = await memberships.SyncManagementFromTwitchAsync(
                    broadcasterId,
                    snapshot.Members,
                    snapshot.AuthoritativeSources,
                    ct
                );
                if (result.IsFailure)
                    _logger.LogWarning(
                        "Management-role reconcile: sync failed for {BroadcasterId}: {Error} ({Code})",
                        broadcasterId,
                        result.ErrorMessage,
                        result.ErrorCode
                    );
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.LogWarning(
                    ex,
                    "Management-role reconcile: failed for {BroadcasterId}; retrying next interval.",
                    broadcasterId
                );
            }
        }
    }
}
