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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Community.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Domain.Stream.Events;

namespace NomNomzBot.Infrastructure.Economy.EventHandlers;

/// <summary>
/// Awards currency for engagement milestones: follows, new subscriptions, resubs, gifted subs, cheers, and
/// incoming raids.
/// Each engagement maps to a named <see cref="Domain.Economy.Enums.EarningSource"/> — the channel must
/// have the corresponding <c>EarningRule</c> enabled for earning to occur (economy.md §3.3). The earn is idempotent
/// via the domain event's <c>EventId</c> so duplicate EventSub deliveries are no-ops.
/// </summary>
public sealed class EngagementEarningHandler(
    ICurrencyEarningService earning,
    IUserService userService
)
    : IEventHandler<FollowEvent>,
        IEventHandler<NewSubscriptionEvent>,
        IEventHandler<ResubscriptionEvent>,
        IEventHandler<GiftSubscriptionEvent>,
        IEventHandler<CheerEvent>,
        IEventHandler<RaidEvent>
{
    public async Task HandleAsync(FollowEvent @event, CancellationToken cancellationToken = default)
    {
        Guid? viewerUserId = await ResolveViewerIdAsync(
            @event.Provider,
            @event.UserId,
            @event.UserLogin,
            @event.UserDisplayName,
            cancellationToken
        );
        if (viewerUserId is null)
            return;

        await earning.ApplyEarningAsync(
            @event.BroadcasterId,
            new(viewerUserId.Value, "Follow", 1, @event.EventId, null, null),
            cancellationToken
        );
    }

    public async Task HandleAsync(
        NewSubscriptionEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        Guid? viewerUserId = await ResolveViewerIdAsync(
            @event.Provider,
            @event.UserId,
            @event.UserDisplayName.ToLowerInvariant(),
            @event.UserDisplayName,
            cancellationToken
        );
        if (viewerUserId is null)
            return;

        await earning.ApplyEarningAsync(
            @event.BroadcasterId,
            new(viewerUserId.Value, "Subscription", 1, @event.EventId, null, null),
            cancellationToken
        );
    }

    public async Task HandleAsync(
        ResubscriptionEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        Guid? viewerUserId = await ResolveViewerIdAsync(
            @event.Provider,
            @event.UserId,
            @event.UserLogin ?? @event.UserDisplayName.ToLowerInvariant(),
            @event.UserDisplayName,
            cancellationToken
        );
        if (viewerUserId is null)
            return;

        await earning.ApplyEarningAsync(
            @event.BroadcasterId,
            new(viewerUserId.Value, "Subscription", 1, @event.EventId, null, null),
            cancellationToken
        );
    }

    // The gifter earns once per gifted sub; the recipients earn nothing, and an anonymous gifter is nobody to pay.
    public async Task HandleAsync(
        GiftSubscriptionEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        if (@event.IsAnonymous)
            return;

        Guid? viewerUserId = await ResolveViewerIdAsync(
            @event.Provider,
            @event.GifterUserId,
            @event.GifterLogin ?? @event.GifterDisplayName.ToLowerInvariant(),
            @event.GifterDisplayName,
            cancellationToken
        );
        if (viewerUserId is null)
            return;

        await earning.ApplyEarningAsync(
            @event.BroadcasterId,
            new(
                viewerUserId.Value,
                "GiftSubscription",
                @event.GiftCount,
                @event.EventId,
                null,
                null
            ),
            cancellationToken
        );
    }

    public async Task HandleAsync(CheerEvent @event, CancellationToken cancellationToken = default)
    {
        Guid? viewerUserId = await ResolveViewerIdAsync(
            @event.Provider,
            @event.UserId,
            @event.UserDisplayName.ToLowerInvariant(),
            @event.UserDisplayName,
            cancellationToken
        );
        if (viewerUserId is null)
            return;

        // Cheer units = actual bits cheered so the rate multiplier is applied against the real donation size.
        await earning.ApplyEarningAsync(
            @event.BroadcasterId,
            new(viewerUserId.Value, "Cheer", @event.Bits, @event.EventId, null, null),
            cancellationToken
        );
    }

    public async Task HandleAsync(RaidEvent @event, CancellationToken cancellationToken = default)
    {
        // Only Twitch has raids, so the event carries no provider.
        Guid? viewerUserId = await ResolveViewerIdAsync(
            AuthEnums.Platform.Twitch,
            @event.FromUserId,
            @event.FromDisplayName.ToLowerInvariant(),
            @event.FromDisplayName,
            cancellationToken
        );
        if (viewerUserId is null)
            return;

        // Raid units = viewer count — lets the rate scale with raid size if desired.
        await earning.ApplyEarningAsync(
            @event.BroadcasterId,
            new(viewerUserId.Value, "Raid", @event.ViewerCount, @event.EventId, null, null),
            cancellationToken
        );
    }

    private async Task<Guid?> ResolveViewerIdAsync(
        string provider,
        string platformUserId,
        string login,
        string displayName,
        CancellationToken ct
    )
    {
        if (string.IsNullOrEmpty(platformUserId))
            return null;

        Result<UserDto> result = await userService.GetOrCreateAsync(
            platformUserId,
            login,
            displayName,
            provider,
            ct
        );
        if (result.IsFailure || !Guid.TryParse(result.Value.Id, out Guid id))
            return null;

        return id;
    }
}
