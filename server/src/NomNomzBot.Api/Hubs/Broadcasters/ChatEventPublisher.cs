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

using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>
/// Stores an event and then pushes it, so a page that loads right after the push already finds it in the history.
/// </summary>
internal static class ChatEventPublisher
{
    /// <summary>Stores and pushes one event line. The stored type decides the live event name.</summary>
    public static async Task PublishAsync(
        IApplicationDbContext db,
        IDashboardNotifier notifier,
        IDomainEvent source,
        string storedType,
        object data,
        CancellationToken ct
    )
    {
        if (source.BroadcasterId == Guid.Empty)
            return;

        await ChannelEventLog.StoreAsync(db, source, storedType, data, ct);
        await notifier.NotifyChannelAsync(
            source.BroadcasterId.ToString(),
            StoredChatEvents.ByStoredType[storedType].Type,
            data,
            ct,
            source: source
        );
    }

    /// <summary>Stores and pushes one redemption. The viewer's own words are pushed, never stored here.</summary>
    public static async Task PublishRedemptionAsync(
        IApplicationDbContext db,
        IDashboardNotifier notifier,
        IDomainEvent source,
        string storedType,
        RedemptionActivityDto redemption,
        CancellationToken ct
    )
    {
        await ChannelEventLog.StoreAsync(
            db,
            source,
            storedType,
            new
            {
                redemption.Kind,
                redemption.RedemptionId,
                redemption.Title,
                redemption.UserId,
                redemption.UserLogin,
                redemption.UserDisplayName,
                redemption.Cost,
                redemption.CostUnit,
            },
            ct
        );
        await notifier.SendRedemptionActivityAsync(source.BroadcasterId.ToString(), redemption, ct);
    }
}
