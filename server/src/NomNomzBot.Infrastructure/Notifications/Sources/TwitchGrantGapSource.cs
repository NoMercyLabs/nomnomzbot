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

using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Domain.Integrations.Events;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Domain.Twitch.Events;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Notifications.Sources;

/// <summary>
/// Twitch features that stopped working because the streamer's grant does not cover them, from the two places
/// the bot records a refusal: EventSub subscription rows Twitch refused (<c>failed</c> with a
/// "Missing required scope" or "missing proper authorization" <c>LastError</c>, see
/// <c>TwitchEventSubHostedService</c>) and the reactive <see cref="ChannelMissingScope"/> rows a refused Helix
/// call writes. Both are fixed by the one-click re-grant on the Integrations page.
/// <para>
/// One item per channel, however many permissions are missing; it names the features that do not work. Its key
/// embeds when each gap was recorded and what Twitch refused, so a later loss surfaces again after a dismissal.
/// A scope the Twitch connection holds is no longer missing.
/// </para>
/// </summary>
public sealed class TwitchGrantGapSource(IApplicationDbContext db) : IActionRequiredSource
{
    private const string KeyPrefix = "twitch-permissions:";
    private const string OtherFeature = "other";
    private const string MissingScopePrefix = "Missing required scope ";
    private const string MissingAuthorizationMarker = "missing proper authorization";

    public string SourceKey => "twitch_permissions";

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [KeyPrefix];

    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } =
    [
        nameof(EventSubSubscriptionStatusChangedEvent),
        nameof(TwitchHelixReauthRequiredEvent),
        nameof(IntegrationConnectedEvent),
    ];

    public async Task<Result<List<ActionRequiredItemDto>>> GetItemsAsync(
        Guid channelId,
        IReadOnlySet<string> dismissedKeys,
        CancellationToken cancellationToken = default
    )
    {
        List<EventSubSubscription> refused = await db
            .EventSubSubscriptions.IgnoreQueryFilters()
            .Where(s =>
                s.BroadcasterId == channelId
                && s.DeletedAt == null
                && s.Enabled
                && s.Status == "failed"
                && s.LastError != null
            )
            .ToListAsync(cancellationToken);
        List<ChannelMissingScope> recordedGaps = await db
            .ChannelMissingScopes.IgnoreQueryFilters()
            .Where(m => m.BroadcasterId == channelId)
            .ToListAsync(cancellationToken);

        HashSet<string> granted = await GrantedScopesAsync(channelId, cancellationToken);

        ActionRequiredItemDto? item = PermissionsItem(refused, recordedGaps, granted);
        List<ActionRequiredItemDto> items = [];
        if (item is not null && !dismissedKeys.Contains(item.Id))
            items.Add(item);

        return Result.Success(items);
    }

    public Task<Result<List<string>>> ResolveDismissalKeysAsync(
        Guid channelId,
        string itemId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success<List<string>>([itemId]));

    private async Task<HashSet<string>> GrantedScopesAsync(
        Guid channelId,
        CancellationToken cancellationToken
    )
    {
        IntegrationConnection? connection = await db
            .IntegrationConnections.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                c =>
                    c.BroadcasterId == channelId
                    && c.Provider == AuthEnums.IntegrationProvider.Twitch
                    && c.DeletedAt == null,
                cancellationToken
            );
        return new(connection?.Scopes ?? [], StringComparer.OrdinalIgnoreCase);
    }

    private static ActionRequiredItemDto? PermissionsItem(
        List<EventSubSubscription> refused,
        List<ChannelMissingScope> recordedGaps,
        HashSet<string> granted
    )
    {
        List<(string Scope, EventSubSubscription Row)> topics =
        [
            .. refused
                .Select(s => (Scope: ScopeOf(s.LastError), Row: s))
                .Where(x => x.Scope is not null && !granted.Contains(x.Scope))
                .Select(x => (x.Scope!, x.Row)),
        ];
        List<ChannelMissingScope> gaps = [.. recordedGaps.Where(g => !granted.Contains(g.Scope))];
        List<EventSubSubscription> unauthorized = Unauthorized(refused);
        List<string> scopes =
        [
            .. topics
                .Select(t => t.Scope)
                .Concat(gaps.Select(g => g.Scope))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.Ordinal),
        ];
        if (scopes.Count == 0 && unauthorized.Count == 0)
            return null;

        List<string> features = FeaturesOf(scopes, gaps, unauthorized.Count > 0);
        Dictionary<string, string> parameters = new() { ["scopes"] = string.Join(',', scopes) };
        if (features.Count > 0)
            parameters["features"] = string.Join(',', features);

        // A refused event feed means events are not arriving at all; a gap found on a Helix read degrades one
        // feature while everything else keeps working.
        bool feedsStopped = topics.Count > 0 || unauthorized.Count > 0;

        return new ActionRequiredItemDto(
            Id: $"{KeyPrefix}{Fingerprint(gaps, topics.Select(t => t.Row).Concat(unauthorized))}",
            Kind: "twitch_permissions_missing",
            Severity: feedsStopped ? "critical" : "warning",
            TitleKey: "attention_permissions_missing_title",
            MessageKey: (features.Count > 0) switch
            {
                true => "attention_permissions_missing_message",
                false => "attention_permissions_missing_unnamed_message",
            },
            Parameters: parameters,
            DetectedAt: gaps.Select(g => g.DetectedAt)
                .Concat(topics.Select(t => t.Row.UpdatedAt))
                .Concat(unauthorized.Select(s => s.UpdatedAt))
                .Min(),
            DeepLinkRoute: DeepLinkRoutes.GrantPermissions,
            SourceUserId: null,
            SourceUserName: null,
            Count: Math.Max(scopes.Count, 1),
            QueueItemIds: []
        );
    }

    private static List<EventSubSubscription> Unauthorized(List<EventSubSubscription> refused) =>
        [
            .. refused.Where(s =>
                // A beta topic is refused on every channel: an operator-side gap the streamer cannot fix.
                s.Version != "beta"
                && ScopeOf(s.LastError) is null
                && s.LastError!.Contains(
                    MissingAuthorizationMarker,
                    StringComparison.OrdinalIgnoreCase
                )
            ),
        ];

    /// <summary>
    /// The feature keys the missing scopes belong to. "other" stands for what no feature names: a scope outside
    /// the map, or a refusal that names no scope. Empty when nothing can be named.
    /// </summary>
    private static List<string> FeaturesOf(
        List<string> scopes,
        List<ChannelMissingScope> gaps,
        bool hasUnnamedRefusals
    )
    {
        List<string?> perScope =
        [
            .. scopes.Select(scope =>
                gaps.Find(g =>
                    string.Equals(g.Scope, scope, StringComparison.OrdinalIgnoreCase)
                )?.Feature
                ?? FeatureScopeMap.FeatureForScope(scope)
            ),
        ];
        List<string> named =
        [
            .. perScope.OfType<string>().Distinct().Order(StringComparer.Ordinal),
        ];
        if (named.Count > 0 && (hasUnnamedRefusals || perScope.Contains(null)))
            named.Add(OtherFeature);
        return named;
    }

    private static string? ScopeOf(string? lastError) =>
        (
            lastError is not null
            && lastError.StartsWith(MissingScopePrefix, StringComparison.OrdinalIgnoreCase)
        ) switch
        {
            true => lastError[MissingScopePrefix.Length..].Trim(),
            false => null,
        };

    /// <summary>
    /// Hash of every recorded gap with its detection time and every refused topic with the error it stored. The
    /// stored error embeds the grant fingerprint at failure time, so a refusal after a re-grant produces a
    /// different key.
    /// </summary>
    private static string Fingerprint(
        List<ChannelMissingScope> gaps,
        IEnumerable<EventSubSubscription> rows
    )
    {
        IEnumerable<string> lines = gaps.Select(g => $"{g.Scope}|{g.DetectedAt.Ticks}")
            .Concat(rows.Select(r => $"{r.EventType}|{r.LastError}"))
            .Order(StringComparer.Ordinal);
        string joined = string.Join('\n', lines);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(joined)))[..16];
    }
}
