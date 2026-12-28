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
/// Remembers that a moderator lifted the restriction a shared ban list or a network nuke put on an account, so the
/// next list leaves that account alone in that channel. A take-back is not a lift by hand.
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

        await MassBanLiftMarks.MarkAsync(db, channelTwitchId, @event.UserId, ct);
        List<NetworkNukeLeg> nuked = await NetworkNukeLegs.FindAsync(
            db,
            channelTwitchId,
            MassBanAction.Restrict,
            [@event.UserId],
            ct
        );
        if (nuked.Exists(leg => leg.StillHolds))
            await MassBanLiftedAccounts.RememberAsync(
                db,
                @event.BroadcasterId,
                [@event.UserId],
                ct
            );
        await db.SaveChangesAsync(ct);
    }
}
