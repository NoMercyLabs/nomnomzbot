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
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Moderation;

/// <inheritdoc cref="IAutoShoutoutSwitchService"/>
public sealed class AutoShoutoutSwitchService(IApplicationDbContext db, IEventBus eventBus)
    : IAutoShoutoutSwitchService
{
    public async Task<Result> SetAsync(Guid broadcasterId, bool on, CancellationToken ct = default)
    {
        Channel? channel = await db.Channels.FirstOrDefaultAsync(
            candidate => candidate.Id == broadcasterId,
            ct
        );
        if (channel is null)
            return Errors.ChannelNotFound(broadcasterId.ToString());

        channel.AutoShoutoutEnabled = on;
        await db.SaveChangesAsync(ct);
        await eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterId,
                Domain = "shoutouts",
                Action = "updated",
            },
            ct
        );
        return Result.Success();
    }
}
