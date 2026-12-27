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

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Stream.Events;
using NomNomzBot.Infrastructure.Moderation.Lockdown;

namespace NomNomzBot.Infrastructure.Moderation.EventHandlers;

/// <summary>Opens a watching wave when a raid arrives.</summary>
public sealed class RaidWaveRaidHandler(
    IServiceScopeFactory scopeFactory,
    ILogger<RaidWaveRaidHandler> logger
) : IEventHandler<RaidEvent>
{
    public async Task HandleAsync(RaidEvent @event, CancellationToken ct)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        try
        {
            using IServiceScope scope = scopeFactory.CreateScope();
            await scope
                .ServiceProvider.GetRequiredService<IRaidDefenceService>()
                .OpenForRaidAsync(@event, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Raid wave could not open in {Channel}", @event.BroadcasterId);
        }
    }
}

/// <summary>
/// Raiders can chat before the raid itself is reported, and that looks like a join burst. The raid ends the
/// lockdown they set off, before the other raid handlers run, so the raid alert still shows.
/// </summary>
public sealed class RaidLiftsJoinBurstLockdownHandler(
    IServiceScopeFactory scopeFactory,
    ILogger<RaidLiftsJoinBurstLockdownHandler> logger
) : IEventHandler<RaidEvent>, IOrderedEventHandler
{
    public int Order => -100;

    public async Task HandleAsync(RaidEvent @event, CancellationToken ct)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        try
        {
            using IServiceScope scope = scopeFactory.CreateScope();
            await scope
                .ServiceProvider.GetRequiredService<JoinBurstLockdown>()
                .LiftForRaidAsync(@event.BroadcasterId, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(
                ex,
                "Lockdown could not be lifted for a raid in {Channel}",
                @event.BroadcasterId
            );
        }
    }
}

/// <summary>Feeds every chat line to the raid defence so a hate raid is seen as a group.</summary>
public sealed class RaidWaveChatHandler(
    IServiceScopeFactory scopeFactory,
    ILogger<RaidWaveChatHandler> logger
) : IEventHandler<ChatMessageReceivedEvent>
{
    public async Task HandleAsync(ChatMessageReceivedEvent @event, CancellationToken ct)
    {
        try
        {
            using IServiceScope scope = scopeFactory.CreateScope();
            await scope
                .ServiceProvider.GetRequiredService<IRaidDefenceService>()
                .ObserveChatAsync(@event, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(
                ex,
                "Raid defence failed on a chat line in {Channel}",
                @event.BroadcasterId
            );
        }
    }
}
