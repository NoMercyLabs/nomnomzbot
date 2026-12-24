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
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Domain.Integrations.Events;

namespace NomNomzBot.Infrastructure.Notifications.Sources;

/// <summary>
/// Integration connections that can no longer be used until the streamer reconnects them: <c>needs_reauth</c>
/// (the refresh failed past the vault's threshold, or Twitch revoked the grant), <c>decrypt_failed</c> (the
/// stored token could not be decrypted) and <c>expired</c>. The key embeds the invalidation instant, so a re-invalidation after a fix mints
/// a NEW key an old dismissal cannot hide.
/// </summary>
public sealed class DeadIntegrationTokenSource(IApplicationDbContext db) : IActionRequiredSource
{
    private const string KeyPrefix = "token:";

    private static readonly HashSet<string> DeadStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        AuthEnums.IntegrationStatus.NeedsReauth,
        AuthEnums.IntegrationStatus.DecryptFailed,
        AuthEnums.IntegrationStatus.Expired,
    };

    public string SourceKey => "integration_tokens";

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [KeyPrefix];

    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } =
    [
        nameof(IntegrationNeedsReauthEvent),
        nameof(IntegrationConnectedEvent),
        nameof(IntegrationDisconnectedEvent),
        nameof(IntegrationTokenRefreshedEvent),
    ];

    public async Task<Result<List<ActionRequiredItemDto>>> GetItemsAsync(
        Guid channelId,
        IReadOnlySet<string> dismissedKeys,
        CancellationToken cancellationToken = default
    )
    {
        List<IntegrationConnection> connections = await db
            .IntegrationConnections.IgnoreQueryFilters()
            .Where(c => c.BroadcasterId == channelId && c.DeletedAt == null)
            .ToListAsync(cancellationToken);

        List<ActionRequiredItemDto> items = [];
        foreach (IntegrationConnection connection in connections)
        {
            if (!DeadStatuses.Contains(connection.Status))
                continue;

            DateTime invalidatedAt =
                connection.LastErrorAt ?? connection.ConnectedAt ?? connection.CreatedAt;
            string key = $"{KeyPrefix}{connection.Id}:{invalidatedAt.Ticks}";
            if (dismissedKeys.Contains(key))
                continue;

            items.Add(
                new ActionRequiredItemDto(
                    Id: key,
                    Kind: "integration_token_dead",
                    Severity: "critical",
                    TitleKey: "attention_integration_reauth_title",
                    MessageKey: MessageKeyFor(connection),
                    Parameters: new()
                    {
                        ["provider"] = connection.Provider,
                        ["failureCount"] = connection.ConsecutiveFailureCount.ToString(),
                    },
                    DetectedAt: invalidatedAt,
                    DeepLinkRoute: DeepLinkRoutes.Integrations,
                    SourceUserId: null,
                    SourceUserName: null,
                    Count: 1,
                    QueueItemIds: []
                )
            );
        }

        return Result.Success(items);
    }

    public Task<Result<List<string>>> ResolveDismissalKeysAsync(
        Guid channelId,
        string itemId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success<List<string>>([itemId]));

    /// <summary>
    /// Expired, undecryptable and refresh-failed connections each say what happened; a <c>needs_reauth</c>
    /// with no refresh failures behind it (a revoked grant) only says it must be reconnected.
    /// </summary>
    private static string MessageKeyFor(IntegrationConnection connection) =>
        connection.Status switch
        {
            AuthEnums.IntegrationStatus.Expired => "attention_integration_expired_message",
            AuthEnums.IntegrationStatus.DecryptFailed =>
                "attention_integration_decrypt_failed_message",
            _ when connection.ConsecutiveFailureCount > 0 =>
                "attention_integration_refresh_failed_message",
            _ => "attention_integration_unusable_message",
        };
}
