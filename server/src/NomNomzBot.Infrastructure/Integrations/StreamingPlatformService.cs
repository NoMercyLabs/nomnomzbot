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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Discord;

namespace NomNomzBot.Infrastructure.Integrations;

/// <inheritdoc cref="IStreamingPlatformService"/>
public sealed class StreamingPlatformService(
    IApplicationDbContext db,
    ITwitchEventSubService eventSub
) : IStreamingPlatformService
{
    private static readonly string[] Platforms =
    [
        AuthEnums.IntegrationProvider.Twitch,
        AuthEnums.IntegrationProvider.YouTube,
        AuthEnums.IntegrationProvider.Kick,
    ];

    public async Task<Result> PrepareDisconnectAsync(
        Guid broadcasterId,
        string provider,
        CancellationToken cancellationToken = default
    )
    {
        string platform = provider.ToLowerInvariant();
        if (platform == AuthEnums.IntegrationProvider.Discord)
            return DiscordShownLink.EnsureLinkedHere(
                await DiscordShownLink.FindAsync(db, broadcasterId, cancellationToken),
                broadcasterId
            );

        if (!Platforms.Contains(platform))
            return Result.Success();

        if (!await HasOtherPlatformAsync(db, broadcasterId, platform, cancellationToken))
            return Result.Failure(
                "Connect another streaming platform first. Your channel needs at least one.",
                "LAST_PLATFORM"
            );

        return (platform == AuthEnums.IntegrationProvider.Twitch) switch
        {
            true => await eventSub.UnsubscribeAllAsync(broadcasterId, cancellationToken),
            false => Result.Success(),
        };
    }

    /// <summary>True when the channel has a working login for a streaming platform besides <paramref name="platform"/>.</summary>
    internal static Task<bool> HasOtherPlatformAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        string platform,
        CancellationToken cancellationToken
    ) =>
        db
            .IntegrationConnections.IgnoreQueryFilters()
            .AnyAsync(
                c =>
                    c.BroadcasterId == broadcasterId
                    && c.DeletedAt == null
                    && c.Status == AuthEnums.IntegrationStatus.Connected
                    && c.Provider != platform
                    && Platforms.Contains(c.Provider),
                cancellationToken
            );
}
