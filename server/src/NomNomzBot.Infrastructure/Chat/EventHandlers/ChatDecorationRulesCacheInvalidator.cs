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

using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Chat.EventHandlers;

/// <summary>
/// Evicts a channel's cached chat-decoration rules (chat-decoration spec §0) the instant one of its feature
/// toggles changes, so the very next chat message reflects the new state instead of waiting out the decorator's
/// 60s cache TTL. <see cref="NomNomzBot.Infrastructure.Platform.FeatureService"/> already publishes
/// <see cref="ChannelConfigChangedEvent"/> for <c>Domain == "features"</c> after every successful toggle
/// (save → publish, the config-CRUD convention) — this handler reacts to that existing signal rather than
/// <c>FeatureService</c> reaching into a chat-module cache key itself, keeping the platform-level feature store
/// ignorant of chat's cache scheme. Any "features" toggle for the channel busts the key (not just the four
/// decoration keys) — a harmless extra cache miss on an unrelated toggle (e.g. <c>custom_code</c>), never a
/// correctness issue.
/// </summary>
public sealed class ChatDecorationRulesCacheInvalidator : IEventHandler<ChannelConfigChangedEvent>
{
    private readonly ChatSharedSetCache _sets;
    private readonly IApplicationDbContext _db;

    public ChatDecorationRulesCacheInvalidator(ChatSharedSetCache sets, IApplicationDbContext db)
    {
        _sets = sets;
        _db = db;
    }

    public async Task HandleAsync(
        ChannelConfigChangedEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        if (@event.BroadcasterId == Guid.Empty || @event.Domain != "features")
            return;

        // Every linked chat keeps its own copy of the main channel's switches.
        List<Guid> channels = await ConfigOwner.ChannelsRunningAsync(
            _db,
            @event.BroadcasterId,
            cancellationToken
        );
        foreach (Guid channel in channels)
            await _sets.RemoveAsync(
                ChatDecorationRulesCacheKeys.Channel(channel),
                cancellationToken
            );
    }
}
