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
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Moderation.MassBan;

/// <summary>
/// Clears an earlier mass ban's Banned mark when the account is unbanned in that channel, so the next mass ban
/// plans the channel again instead of skipping it as already banned.
/// </summary>
public sealed class MassBanUnbanHandler(IApplicationDbContext db) : IEventHandler<UserUnbannedEvent>
{
    public async Task HandleAsync(UserUnbannedEvent @event, CancellationToken ct = default)
    {
        List<MassBanBatch> batches = await db
            .MassBanBatches.Include(b => b.Targets)
            .Where(b =>
                b.ChannelId == @event.BroadcasterId
                && b.Targets.Any(t => t.Banned && t.TwitchUserId == @event.TargetUserId)
            )
            .ToListAsync(ct);
        if (batches.Count == 0)
            return;

        // An unban leaves a restriction in place, so the list still holds an account that is restricted.
        HashSet<string> restricted = await MassBanAccountFacts.RestrictedNowAsync(
            db,
            @event.BroadcasterId,
            [@event.TargetUserId],
            ct
        );
        if (restricted.Count > 0)
            batches.RemoveAll(batch => batch.Action == MassBanAction.Restrict);

        foreach (
            MassBanBatchTarget target in batches
                .SelectMany(b => b.Targets)
                .Where(t => t.Banned && t.TwitchUserId == @event.TargetUserId)
        )
        {
            target.Banned = false;
            target.Error = null;
        }
        await db.SaveChangesAsync(ct);
    }
}
