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
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.BackgroundServices;

/// <summary>
/// Looks once per start for wallets with points on a Kick or YouTube channel that is linked to a main channel.
/// Points commands read the main channel, so those points are out of sight. It only warns and moves nothing.
/// </summary>
public sealed class LinkedChannelWalletCheckService(
    IServiceScopeFactory scopeFactory,
    ILogger<LinkedChannelWalletCheckService> logger
) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await RunOnceAsync(stoppingToken);
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(ex, "The check for wallets on linked channels failed.");
        }
    }

    internal async Task RunOnceAsync(CancellationToken ct)
    {
        using IServiceScope scope = scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        int wallets = await db
            .CurrencyAccounts.IgnoreQueryFilters()
            .CountAsync(
                wallet =>
                    wallet.DeletedAt == null
                    && wallet.Balance != 0
                    && db.Channels.Any(linked =>
                        linked.Id == wallet.BroadcasterId
                        && linked.DeletedAt == null
                        && linked.Provider != AuthEnums.Platform.Twitch
                        && db.Channels.Any(main =>
                            main.OwnerUserId == linked.OwnerUserId
                            && main.DeletedAt == null
                            && main.Provider == AuthEnums.Platform.Twitch
                        )
                    ),
                ct
            );
        if (wallets > 0)
            logger.LogWarning(
                "{WalletCount} wallets with points are on a linked Kick or YouTube channel. Points commands use the main channel, so these points are not shown. Nothing was moved.",
                wallets
            );
    }
}
