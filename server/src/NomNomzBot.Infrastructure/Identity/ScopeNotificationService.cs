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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.DTOs.Twitch;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The general missing-scope mechanism (identity-auth §3.4a). One service owns the full lifecycle of "a feature
/// needs a scope the streamer token doesn't have": reactive detection (record a real Helix <c>missing_scope</c>
/// failure), the dashboard read model (proactive feature-gated gaps ∪ reactive runtime gaps), and clearing a gap
/// once a re-grant restores the scope. It derives required scopes from the offered-feature → scope registry
/// (<see cref="FeatureScopeMap"/>), so it covers any scope/any feature and can never disagree with the grant-aware
/// enable flow that reads the same registry.
/// </summary>
public sealed class ScopeNotificationService : IScopeNotificationService
{
    private readonly IApplicationDbContext _db;
    private readonly TwitchScopeRegistry _scopeRegistry;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ScopeNotificationService> _logger;

    public ScopeNotificationService(
        IApplicationDbContext db,
        TwitchScopeRegistry scopeRegistry,
        TimeProvider timeProvider,
        ILogger<ScopeNotificationService> logger
    )
    {
        _db = db;
        _scopeRegistry = scopeRegistry;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<Result<bool>> RecordMissingScopeAsync(
        Guid broadcasterId,
        string scope,
        string? feature,
        CancellationToken ct = default
    )
    {
        if (broadcasterId == Guid.Empty || string.IsNullOrWhiteSpace(scope))
            return Result.Success(false);

        IntegrationConnection? connection = await TwitchConnectionAsync(broadcasterId, ct);
        if (connection is null)
            // No Twitch connection to attribute the gap to (app/bot-token call) — nothing to surface here.
            return Result.Success(false);

        // A stale failure for a scope the connection actually holds must not get stuck as a recorded gap.
        HashSet<string> granted = new(connection.Scopes, StringComparer.OrdinalIgnoreCase);
        if (granted.Contains(scope))
            return Result.Success(false);

        ChannelMissingScope? existing = await _db.ChannelMissingScopes.FirstOrDefaultAsync(
            m => m.BroadcasterId == broadcasterId && m.Scope == scope,
            ct
        );
        if (existing is not null)
        {
            // Already recorded — keep the first-known feature attribution but never duplicate.
            if (existing.Feature is null && feature is not null)
            {
                existing.Feature = feature;
                await _db.SaveChangesAsync(ct);
            }
            return Result.Success(false);
        }

        _db.ChannelMissingScopes.Add(
            new()
            {
                BroadcasterId = broadcasterId,
                Scope = scope,
                Feature = feature ?? FeatureScopeMap.FeatureForScope(scope),
                DetectedAt = _timeProvider.GetUtcNow().UtcDateTime,
            }
        );
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Recorded missing Twitch scope '{Scope}' for channel {BroadcasterId} (blocks feature '{Feature}')",
            scope,
            broadcasterId,
            feature ?? FeatureScopeMap.FeatureForScope(scope) ?? "unknown"
        );
        return Result.Success(true);
    }

    public async Task<Result<MissingScopesDto>> GetMissingScopesAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        IntegrationConnection? connection = await TwitchConnectionAsync(broadcasterId, ct);
        if (connection is null)
            return Result.Failure<MissingScopesDto>(
                "This channel has no Twitch connection.",
                "NOT_FOUND"
            );

        HashSet<string> granted = new(connection.Scopes, StringComparer.OrdinalIgnoreCase);

        // Which scopes were detected missing at runtime — keyed for lookup.
        Dictionary<string, ChannelMissingScope> runtime = await _db
            .ChannelMissingScopes.Where(m => m.BroadcasterId == broadcasterId)
            .ToDictionaryAsync(m => m.Scope, StringComparer.OrdinalIgnoreCase, ct);

        // The proactive truth: every offered feature's required scope the connection does not hold. Grouped per
        // scope with the feature(s) it blocks, so one scope that gates several features renders as one row.
        Dictionary<string, SortedSet<string>> featuresByScope = new(
            StringComparer.OrdinalIgnoreCase
        );
        foreach (KeyValuePair<string, IReadOnlyList<string>> feature in FeatureScopeMap.Features)
        foreach (string scope in feature.Value)
        {
            if (granted.Contains(scope))
                continue;
            if (!featuresByScope.TryGetValue(scope, out SortedSet<string>? features))
            {
                features = new(StringComparer.Ordinal);
                featuresByScope[scope] = features;
            }
            features.Add(feature.Key);
        }

        // FeatureScopeMap only covers toggleable features. An always-on Helix-backed action (e.g. the shoutout
        // builtin's moderator:manage:shoutouts) has no feature key to key off, so without this second pass its
        // scope gap was invisible here — surfacing only reactively, after a live 403 already broke the action on
        // stream. TwitchScopeRegistry.FullCatalogue is every scope the code actually needs — Helix-reflected AND
        // the EventSub-only residuals (progressive login no longer requests either up front) — so this closes
        // that gap: a channel missing ANY code-required scope shows up the moment this runs, not after it fails.
        foreach (string scope in _scopeRegistry.FullCatalogue)
        {
            if (granted.Contains(scope) || featuresByScope.ContainsKey(scope))
                continue;
            featuresByScope[scope] = new(StringComparer.Ordinal);
        }

        // A runtime-detected scope that is not in any offered-feature map still surfaces (a raw Helix gap).
        foreach (string scope in runtime.Keys)
            if (!granted.Contains(scope) && !featuresByScope.ContainsKey(scope))
                featuresByScope[scope] = new(StringComparer.Ordinal);

        List<MissingScopeDto> rows =
        [
            .. featuresByScope
                .OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => new MissingScopeDto(
                    Scope: kv.Key,
                    Features: [.. kv.Value],
                    DetectedAtRuntime: runtime.ContainsKey(kv.Key)
                )),
        ];

        return Result.Success(new MissingScopesDto(connection.Status, rows));
    }

    public async Task<Result<IReadOnlyList<string>>> ClearResolvedAsync(
        Guid broadcasterId,
        IReadOnlyCollection<string> grantedScopes,
        CancellationToken ct = default
    )
    {
        if (broadcasterId == Guid.Empty)
            return Result.Success<IReadOnlyList<string>>([]);

        HashSet<string> granted = new(grantedScopes, StringComparer.OrdinalIgnoreCase);

        List<ChannelMissingScope> recorded = await _db
            .ChannelMissingScopes.Where(m => m.BroadcasterId == broadcasterId)
            .ToListAsync(ct);

        List<ChannelMissingScope> resolved = [.. recorded.Where(m => granted.Contains(m.Scope))];
        if (resolved.Count == 0)
            return Result.Success<IReadOnlyList<string>>([]);

        _db.ChannelMissingScopes.RemoveRange(resolved);
        await _db.SaveChangesAsync(ct);

        IReadOnlyList<string> clearedScopes = [.. resolved.Select(m => m.Scope)];
        _logger.LogInformation(
            "Cleared {Count} resolved missing-scope gap(s) for channel {BroadcasterId}: {Scopes}",
            clearedScopes.Count,
            broadcasterId,
            string.Join(", ", clearedScopes)
        );
        return Result.Success(clearedScopes);
    }

    public async Task<Result<IReadOnlyList<string>>> BuildRegrantScopeSetAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result<MissingScopesDto> missing = await GetMissingScopesAsync(broadcasterId, ct);
        if (missing.IsFailure)
            return missing.WithValue<IReadOnlyList<string>>(null!);

        // Nothing missing is fine: Reconnect on the Integrations page asks for the same set again.
        IntegrationConnection? connection = await TwitchConnectionAsync(broadcasterId, ct);
        if (connection is null)
            return Result.Failure<IReadOnlyList<string>>(
                "This channel has no Twitch connection.",
                "NOT_FOUND"
            );

        // The additive union: keep every currently-granted scope (silent re-consent) and add the missing ones, so
        // the operator never loses a permission by re-granting. Deduplicated case-insensitively, stably ordered.
        SortedSet<string> union = new(connection.Scopes, StringComparer.OrdinalIgnoreCase);
        foreach (MissingScopeDto row in missing.Value.Scopes)
            union.Add(row.Scope);

        return Result.Success<IReadOnlyList<string>>([.. union]);
    }

    /// <summary>The streamer-token Twitch connection for the channel, or null when none exists.</summary>
    private async Task<IntegrationConnection?> TwitchConnectionAsync(
        Guid broadcasterId,
        CancellationToken ct
    ) =>
        await _db
            .IntegrationConnections.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                c =>
                    c.BroadcasterId == broadcasterId
                    && c.Provider == AuthEnums.IntegrationProvider.Twitch
                    && c.DeletedAt == null,
                ct
            );
}
