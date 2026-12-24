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

using NomNomzBot.Domain.Community.Events;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Domain.Stream.Events;

namespace NomNomzBot.Infrastructure.Economy;

/// <summary>What one engagement event earns: who, from which source, and for how many units.</summary>
internal sealed record EarningClaim(
    Guid BroadcasterId,
    Guid EventId,
    EarningSource Source,
    long Units,
    string Provider,
    string PlatformUserId,
    string Login,
    string DisplayName
);

/// <summary>
/// The one place that says who earns what for an engagement event. The live handler and the one-time history
/// run both read it, so they always agree.
/// </summary>
internal static class EngagementEarningClaims
{
    private const string PowerUp = "power_up";

    /// <summary>The claim of an event, or null when it pays nobody.</summary>
    public static EarningClaim? From(IDomainEvent @event)
    {
        EarningClaim? claim = @event switch
        {
            FollowEvent follow => new(
                follow.BroadcasterId,
                follow.EventId,
                EarningSource.Follow,
                1,
                follow.Provider,
                follow.UserId,
                follow.UserLogin,
                follow.UserDisplayName
            ),
            // The receiver of a gift paid nothing: the gifter earns through GiftSubscriptionEvent.
            NewSubscriptionEvent { IsGift: false } subscription => new(
                subscription.BroadcasterId,
                subscription.EventId,
                EarningSource.Subscription,
                1,
                subscription.Provider,
                subscription.UserId,
                subscription.UserDisplayName.ToLowerInvariant(),
                subscription.UserDisplayName
            ),
            ResubscriptionEvent resub => new(
                resub.BroadcasterId,
                resub.EventId,
                EarningSource.Subscription,
                1,
                resub.Provider,
                resub.UserId,
                resub.UserLogin ?? resub.UserDisplayName.ToLowerInvariant(),
                resub.UserDisplayName
            ),
            GiftSubscriptionEvent { IsAnonymous: false } gift => new(
                gift.BroadcasterId,
                gift.EventId,
                EarningSource.GiftSubscription,
                gift.GiftCount,
                gift.Provider,
                gift.GifterUserId,
                gift.GifterLogin ?? gift.GifterDisplayName.ToLowerInvariant(),
                gift.GifterDisplayName
            ),
            CheerEvent { IsAnonymous: false } cheer => new(
                cheer.BroadcasterId,
                cheer.EventId,
                EarningSource.Cheer,
                cheer.Bits,
                cheer.Provider,
                cheer.UserId,
                cheer.UserDisplayName.ToLowerInvariant(),
                cheer.UserDisplayName
            ),
            // Type "cheer" is the same bits as the CheerEvent, so only a power-up pays here.
            BitsUsedEvent { Type: PowerUp } bits => new(
                bits.BroadcasterId,
                bits.EventId,
                EarningSource.Cheer,
                bits.Bits,
                AuthEnums.Platform.Twitch,
                bits.UserId,
                bits.UserLogin,
                bits.UserDisplayName
            ),
            // Only Twitch has raids, so the event carries no provider.
            RaidEvent raid => new(
                raid.BroadcasterId,
                raid.EventId,
                EarningSource.Raid,
                raid.ViewerCount,
                AuthEnums.Platform.Twitch,
                raid.FromUserId,
                raid.FromDisplayName.ToLowerInvariant(),
                raid.FromDisplayName
            ),
            _ => null,
        };
        return string.IsNullOrEmpty(claim?.PlatformUserId) ? null : claim;
    }
}
