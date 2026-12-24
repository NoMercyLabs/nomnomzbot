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
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Domain.Twitch.Events;

namespace NomNomzBot.Infrastructure.Notifications.Sources;

/// <summary>
/// The channel banned the bot. One entry per ban, however many topics Twitch revoked for it; it is read from the
/// live state, so it goes away by itself once the ban is over. A disconnected sign-in is a state of its own
/// (<see cref="DeadIntegrationTokenSource"/>), because it needs another step.
/// </summary>
public sealed class BotBannedSource(IBotChannelAccessReader accessReader) : IActionRequiredSource
{
    private const string KeyPrefix = "bot-banned:";

    public string SourceKey => "bot_banned";

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [KeyPrefix];

    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } =
    [nameof(EventSubRevokedEvent), nameof(EventSubSubscriptionStatusChangedEvent)];

    public async Task<Result<List<ActionRequiredItemDto>>> GetItemsAsync(
        Guid channelId,
        IReadOnlySet<string> dismissedKeys,
        CancellationToken cancellationToken = default
    )
    {
        BotChannelAccess access = await accessReader.ReadAsync(channelId, cancellationToken);
        if (access.Ban is null)
            return Result.Success<List<ActionRequiredItemDto>>([]);

        BotChannelBan ban = access.Ban;
        string key = $"{KeyPrefix}{channelId}:{ban.Since.Ticks}";
        if (dismissedKeys.Contains(key))
            return Result.Success<List<ActionRequiredItemDto>>([]);

        ActionRequiredItemDto item = new(
            Id: key,
            Kind: "bot_banned",
            Severity: "critical",
            TitleKey: "attention_bot_banned_title",
            MessageKey: "attention_bot_banned_message",
            Parameters: new() { ["botName"] = ban.BotUsername },
            DetectedAt: ban.Since,
            DeepLinkRoute: DeepLinkRoutes.PeopleOverview,
            SourceUserId: ban.BotTwitchUserId,
            SourceUserName: ban.BotUsername,
            Count: 1,
            QueueItemIds: []
        );
        return Result.Success<List<ActionRequiredItemDto>>([item]);
    }

    public Task<Result<List<string>>> ResolveDismissalKeysAsync(
        Guid channelId,
        string itemId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success<List<string>>([itemId]));
}
