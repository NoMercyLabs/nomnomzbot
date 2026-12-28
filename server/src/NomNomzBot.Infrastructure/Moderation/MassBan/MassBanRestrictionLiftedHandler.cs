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
/// Remembers that a moderator lifted the restriction a shared ban list put on an account, so the next list leaves
/// that account alone in that channel. An account whose list is being taken back is not lifted by hand.
/// </summary>
public sealed class MassBanRestrictionLiftedHandler(IApplicationDbContext db)
    : IEventHandler<SuspiciousUserUpdatedEvent>,
        // It only records, and a channel that never onboarded can be on a list too.
        IOnboardingExemptHandler
{
    public async Task HandleAsync(SuspiciousUserUpdatedEvent @event, CancellationToken ct = default)
    {
        if (LowTrustStatuses.Normalize(@event.LowTrustStatus) == LowTrustStatuses.Restricted)
            return;

        string? channelTwitchId = await db
            .Channels.Where(channel => channel.Id == @event.BroadcasterId)
            .Select(channel => channel.TwitchChannelId)
            .FirstOrDefaultAsync(ct);
        if (string.IsNullOrEmpty(channelTwitchId))
            return;

        List<MassBanBatchTarget> restricted = await db
            .MassBanBatches.Where(batch =>
                batch.ChannelTwitchId == channelTwitchId && batch.Action == MassBanAction.Restrict
            )
            .SelectMany(batch => batch.Targets)
            .Where(target =>
                target.TwitchUserId == @event.UserId
                && target.Banned
                && target.NextAttemptAt == null
            )
            .ToListAsync(ct);
        if (restricted.Count == 0)
            return;

        foreach (MassBanBatchTarget target in restricted)
        {
            target.Banned = false;
            target.Error = MassBanTargetMark.LiftedByHand;
        }
        await db.SaveChangesAsync(ct);
    }
}
