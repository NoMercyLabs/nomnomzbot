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
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Content.Commands.EventHandlers;

/// <summary>
/// Onboarding seed job (Commands / event-responses domain): seeds the default (disabled) event-response
/// row for every catalog event type for the newly-onboarded channel immediately, instead of waiting for
/// <see cref="EventResponseDefaultsSeeder"/>'s next full-startup pass (order 81). Delegates to that same
/// seeder — scoped to this one channel via <see cref="EventResponseDefaultsSeeder.SeedAsync(Guid?, CancellationToken)"/>
/// — so there is exactly one idempotent upsert-by-natural-key implementation, never a duplicate. Mirrors
/// <c>DefaultCommandsSeedOnOnboardingHandler</c> (same domain, sibling entity). Independently resilient —
/// caught + logged, never propagated, so it cannot affect the other onboarding seed jobs.
/// </summary>
public sealed class EventResponseDefaultsSeedOnOnboardingHandler(
    EventResponseDefaultsSeeder seeder,
    RaidResponseFlowSeeder raidResponseSeeder,
    CheerResponseFlowSeeder cheerResponseSeeder,
    RaidFlowSeeder raidCommandSeeder,
    RaidStartFlowSeeder raidStartSeeder,
    RaidCommitFlowSeeder raidCommitSeeder,
    IApplicationDbContext db,
    ILogger<EventResponseDefaultsSeedOnOnboardingHandler> logger
) : IEventHandler<ChannelOnboardedEvent>
{
    public async Task HandleAsync(ChannelOnboardedEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        try
        {
            // This event also fires at each sign-in and boot. Only a channel with no response rows yet is
            // new; the raid flows stop a stream, so an existing channel never gets them from here.
            bool isNewChannel = !await db
                .EventResponses.IgnoreQueryFilters()
                .AnyAsync(response => response.BroadcasterId == @event.BroadcasterId, ct);

            await seeder.SeedAsync(@event.BroadcasterId, ct);
            await raidResponseSeeder.SeedAsync(@event.BroadcasterId, ct);
            await cheerResponseSeeder.SeedAsync(@event.BroadcasterId, ct);

            if (isNewChannel)
            {
                await raidCommandSeeder.SeedAsync(@event.BroadcasterId, ct);
                await raidStartSeeder.SeedNewChannelAsync(@event.BroadcasterId, ct);
                await raidCommitSeeder.SeedNewChannelAsync(@event.BroadcasterId, ct);
            }

            logger.LogInformation(
                "Onboarding seed (event responses): default triggers seeded for {BroadcasterId} ({Name})",
                @event.BroadcasterId,
                @event.Name
            );
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(
                ex,
                "Onboarding seed (event responses): failed for {BroadcasterId}",
                @event.BroadcasterId
            );
        }
    }
}
