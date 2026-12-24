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

namespace NomNomzBot.Infrastructure.Notifications.Sources;

/// <summary>
/// The channel's dedicated bot is not a Twitch moderator there, as last observed from Twitch
/// (<c>Channel.BotIsModerator</c>, kept true by <see cref="IBotModeratorStatusService"/>). Reported only for the
/// bot that currently speaks in the channel: a status observed for a replaced bot is stale and says nothing. The
/// key embeds when the status last changed, so a bot that is de-modded again after a dismissal surfaces again.
/// A banned bot is not reported here: the ban entry (<see cref="BotBannedSource"/>) names both steps.
/// </summary>
public sealed class BotNotModeratorSource(
    IBotModeratorStatusReader statusReader,
    IBotChannelAccessReader accessReader
) : IActionRequiredSource
{
    private const string KeyPrefix = "bot-not-moderator:";

    public string SourceKey => "bot_moderator";

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [KeyPrefix];

    // The status service pushes the inbox change itself whenever the status changes value.
    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } = [];

    public async Task<Result<List<ActionRequiredItemDto>>> GetItemsAsync(
        Guid channelId,
        IReadOnlySet<string> dismissedKeys,
        CancellationToken cancellationToken = default
    )
    {
        BotModeratorReading reading = await statusReader.ReadAsync(channelId, cancellationToken);
        if (
            reading
            is not {
                Standing: BotModeratorStanding.NotModerator,
                Bot: not null,
                ChangedAt: not null
            }
        )
            return Result.Success<List<ActionRequiredItemDto>>([]);

        ChannelTwitchBot bot = reading.Bot;
        BotChannelAccess access = await accessReader.ReadAsync(channelId, cancellationToken);
        if (access.Ban?.BotTwitchUserId == bot.TwitchUserId)
            return Result.Success<List<ActionRequiredItemDto>>([]);

        DateTime changedAt = reading.ChangedAt.Value;
        string key = $"{KeyPrefix}{channelId}:{changedAt.Ticks}";
        if (dismissedKeys.Contains(key))
            return Result.Success<List<ActionRequiredItemDto>>([]);

        ActionRequiredItemDto item = new(
            Id: key,
            Kind: "bot_not_moderator",
            Severity: "warning",
            TitleKey: "attention_bot_not_moderator_title",
            MessageKey: "attention_bot_not_moderator_message",
            Parameters: new() { ["botName"] = bot.Username },
            DetectedAt: changedAt,
            DeepLinkRoute: DeepLinkRoutes.PeopleOverview,
            SourceUserId: bot.TwitchUserId,
            SourceUserName: bot.Username,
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
