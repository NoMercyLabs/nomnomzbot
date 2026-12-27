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

using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Discord;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Stream.Events;

namespace NomNomzBot.Infrastructure.Discord.EventHandlers;

/// <summary>
/// The <c>go_live</c> Discord trigger (discord.md §2). On <see cref="ChannelOnlineEvent"/> it hands off to
/// <see cref="IDiscordNotificationDispatcher"/>, which gates on both-opt-in and dedupes so one stream session
/// posts at most once. A no-op when no enabled <c>go_live</c> rule exists for the channel (the dispatcher
/// returns <c>NOT_FOUND</c>, swallowed here — go-live posting is best-effort and must not affect the live flow).
/// The dedupe key is the stream start instant: one go-live post per session start.
/// </summary>
public sealed class DiscordGoLiveNotificationHandler : IEventHandler<ChannelOnlineEvent>
{
    private const string Trigger = "go_live";

    private readonly IDiscordNotificationDispatcher _dispatcher;
    private readonly IOutboundSanctionAccessor _sanctions;
    private readonly ILogger<DiscordGoLiveNotificationHandler> _logger;

    public DiscordGoLiveNotificationHandler(
        IDiscordNotificationDispatcher dispatcher,
        IOutboundSanctionAccessor sanctions,
        ILogger<DiscordGoLiveNotificationHandler> logger
    )
    {
        _dispatcher = dispatcher;
        _sanctions = sanctions;
        _logger = logger;
    }

    public async Task HandleAsync(
        ChannelOnlineEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        // One dispatch per stream session start (the Stream's Guid is not available on this event — the live
        // Stream id is a ULID string — so the session start instant is the dedupe discriminator).
        string dedupeKey = DiscordLivePosts.DedupeKey(@event.Provider, @event.StartedAt);

        Dictionary<string, string> templateData = new(StringComparer.OrdinalIgnoreCase)
        {
            ["broadcaster"] = @event.BroadcasterDisplayName,
            ["channel.name"] = @event.BroadcasterDisplayName,
            ["channel.title"] = @event.StreamTitle,
            ["channel.game"] = @event.GameName,
            ["title"] = @event.StreamTitle,
            ["game"] = @event.GameName,
            ["provider"] = @event.Provider,
        };

        // Posting to the broadcaster's Discord server is the same class of act as the live-role assignment
        // this event also drives. It is allowed here because the broadcaster configured a go-live rule, and
        // the sanction names that setting so the post is traceable to it.
        using IDisposable sanction = _sanctions.Begin(
            OutboundSanction.ChannelConfiguration("discord_go_live_notification")
        );

        Result<DiscordDispatchOutcomeDto> result = await _dispatcher.DispatchAsync(
            new(
                @event.BroadcasterId,
                Trigger,
                dedupeKey,
                StreamId: null,
                templateData,
                LiveSince: @event.StartedAt,
                LiveProvider: @event.Provider
            ),
            cancellationToken
        );

        // NOT_FOUND simply means no go_live rule is configured — that is the expected no-op, not an error.
        if (result.IsFailure && result.ErrorCode != "NOT_FOUND")
            _logger.LogWarning(
                "Discord go-live dispatch failed for {BroadcasterId}: {Error}",
                @event.BroadcasterId,
                result.ErrorMessage
            );
    }
}
