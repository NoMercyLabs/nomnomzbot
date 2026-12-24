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
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Domain.Stream.Events;

namespace NomNomzBot.Infrastructure.Economy.EventHandlers;

/// <summary>
/// Awards currency for engagement milestones: follows, new subscriptions, resubs, gifted subs, cheers, power-ups
/// and incoming raids. <see cref="EngagementEarningClaims"/> says who earns what; the channel must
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
        IEventHandler<BitsUsedEvent>,
        IEventHandler<RaidEvent>
{
    public Task HandleAsync(FollowEvent @event, CancellationToken cancellationToken = default) =>
        PayAsync(@event, cancellationToken);

    public Task HandleAsync(
        NewSubscriptionEvent @event,
        CancellationToken cancellationToken = default
    ) => PayAsync(@event, cancellationToken);

    public Task HandleAsync(
        ResubscriptionEvent @event,
        CancellationToken cancellationToken = default
    ) => PayAsync(@event, cancellationToken);

    public Task HandleAsync(
        GiftSubscriptionEvent @event,
        CancellationToken cancellationToken = default
    ) => PayAsync(@event, cancellationToken);

    public Task HandleAsync(CheerEvent @event, CancellationToken cancellationToken = default) =>
        PayAsync(@event, cancellationToken);

    public Task HandleAsync(BitsUsedEvent @event, CancellationToken cancellationToken = default) =>
        PayAsync(@event, cancellationToken);

    public Task HandleAsync(RaidEvent @event, CancellationToken cancellationToken = default) =>
        PayAsync(@event, cancellationToken);

    private async Task PayAsync(IDomainEvent @event, CancellationToken ct)
    {
        if (EngagementEarningClaims.From(@event) is not { } claim)
            return;

        Result<UserDto> viewer = await userService.GetOrCreateAsync(
            claim.PlatformUserId,
            claim.Login,
            claim.DisplayName,
            claim.Provider,
            ct
        );
        if (viewer.IsFailure || !Guid.TryParse(viewer.Value.Id, out Guid viewerUserId))
            return;

        await earning.ApplyEarningAsync(
            claim.BroadcasterId,
            new(
                viewerUserId,
                claim.Source.ToString(),
                claim.Units,
                claim.EventId,
                ViewerRoleLevel: null,
                Context: null
            ),
            ct
        );
    }
}
