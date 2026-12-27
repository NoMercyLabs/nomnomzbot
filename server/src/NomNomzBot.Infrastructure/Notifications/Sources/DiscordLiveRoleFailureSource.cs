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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Domain.Discord.Entities;
using NomNomzBot.Domain.Platform.Events;

namespace NomNomzBot.Infrastructure.Notifications.Sources;

/// <summary>
/// Discord live roles the bot could not give or take away. A change that works clears the item. The key
/// carries the failure time, so a new failure after a dismissal comes back.
/// </summary>
public sealed class DiscordLiveRoleFailureSource(IApplicationDbContext db) : IActionRequiredSource
{
    private const string KeyPrefix = "discord-live-role-failed:";

    public string SourceKey => "discord_live_role";

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [KeyPrefix];

    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } =
    [nameof(ChannelConfigChangedEvent)];

    public async Task<Result<List<ActionRequiredItemDto>>> GetItemsAsync(
        Guid channelId,
        IReadOnlySet<string> dismissedKeys,
        CancellationToken cancellationToken = default
    )
    {
        List<DiscordLiveRoleConfig> failures = await db
            .DiscordLiveRoleConfigs.IgnoreQueryFilters()
            .Where(config =>
                config.BroadcasterId == channelId
                && config.DeletedAt == null
                && config.Enabled
                && config.LastErrorAt != null
            )
            .ToListAsync(cancellationToken);

        List<ActionRequiredItemDto> items =
        [
            .. failures.Select(ToItem).Where(item => !dismissedKeys.Contains(item.Id)),
        ];
        return Result.Success(items);
    }

    public Task<Result<List<string>>> ResolveDismissalKeysAsync(
        Guid channelId,
        string itemId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success<List<string>>([itemId]));

    private static ActionRequiredItemDto ToItem(DiscordLiveRoleConfig failure)
    {
        DateTime failedAt = failure.LastErrorAt.GetValueOrDefault();
        return new(
            Id: $"{KeyPrefix}{failure.Id}:{failedAt.Ticks}",
            Kind: "discord_live_role_failed",
            Severity: "warning",
            TitleKey: "attention_discord_live_role_failed_title",
            MessageKey: "attention_discord_live_role_failed_message",
            Parameters: new Dictionary<string, string>(),
            DetectedAt: failedAt,
            DeepLinkRoute: DeepLinkRoutes.Discord,
            SourceUserId: null,
            SourceUserName: null,
            Count: 1,
            QueueItemIds: []
        );
    }
}
