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
using NomNomzBot.Application.Contracts.Twitch.WebApi;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Domain.Chat.Entities;

namespace NomNomzBot.Infrastructure.Notifications.Sources;

/// <summary>
/// A chat feature built on Twitch's web API stopped working for the channel owner. One item per broken
/// spell: the key holds the moment it broke, so failed re-checks never add a second notice. It names the
/// feature and says what to do: nothing (it comes back by itself), or enter the token again.
/// </summary>
public sealed class TwitchWebCapabilitySource(IApplicationDbContext db) : IActionRequiredSource
{
    private const string KeyPrefix = "twitch-web:";

    private static readonly Dictionary<string, string> TitleKeys = new(StringComparer.Ordinal)
    {
        [TwitchWebCapabilities.WornBadge] = "attention_twitch_web_worn_badge_title",
    };

    public string SourceKey => "twitch_web";

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [KeyPrefix];

    // The health store pushes the inbox change itself when a state changes.
    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } = [];

    public async Task<Result<List<ActionRequiredItemDto>>> GetItemsAsync(
        Guid channelId,
        IReadOnlySet<string> dismissedKeys,
        CancellationToken cancellationToken = default
    )
    {
        List<TwitchWebCapabilityState> broken = await db
            .TwitchWebCapabilityStates.AsNoTracking()
            .Where(row =>
                row.BroadcasterId == channelId && row.State == TwitchWebHealthStates.Broken
            )
            .ToListAsync(cancellationToken);

        List<ActionRequiredItemDto> items =
        [
            .. broken
                .Select(row =>
                    (Row: row, Key: $"{KeyPrefix}{row.Capability}:{row.ChangedAt.Ticks}")
                )
                .Where(entry => !dismissedKeys.Contains(entry.Key))
                .Select(entry => ToItem(entry.Row, entry.Key)),
        ];
        return Result.Success(items);
    }

    public Task<Result<List<string>>> ResolveDismissalKeysAsync(
        Guid channelId,
        string itemId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success<List<string>>([itemId]));

    private static ActionRequiredItemDto ToItem(TwitchWebCapabilityState row, string key) =>
        new(
            Id: key,
            Kind: "twitch_web_capability_broken",
            Severity: "warning",
            TitleKey: TitleKeys[row.Capability],
            MessageKey: MessageKey(row.Reason),
            Parameters: new(),
            DetectedAt: row.ChangedAt,
            DeepLinkRoute: DeepLinkRoutes.ChatOneChannel,
            SourceUserId: null,
            SourceUserName: null,
            Count: 1,
            QueueItemIds: []
        );

    private static string MessageKey(string? reason) =>
        reason switch
        {
            TwitchWebBrokenReasons.SignInEnded => "attention_twitch_web_sign_in_ended_message",
            TwitchWebBrokenReasons.BrowserCheck => "attention_twitch_web_browser_check_message",
            _ => "attention_twitch_web_broken_message",
        };
}
