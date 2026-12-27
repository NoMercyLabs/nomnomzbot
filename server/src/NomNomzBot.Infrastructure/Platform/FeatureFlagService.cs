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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Platform;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Domain.Platform.Entities;

namespace NomNomzBot.Infrastructure.Platform;

/// <summary>
/// Evaluates feature flags with the staged-rollout precedence (rollout-updates §5): an unexpired tenant override
/// wins; else the gates of the global definition (<see cref="FeatureFlagGates"/>). The consent gate reads the
/// consents of the channel's owner. The rollout bucket uses a process-independent FNV-1a hash of
/// <c>BroadcasterId:Key</c> — never <c>GetHashCode</c> — so a channel's in/out decision is stable across instances
/// and monotonic as the percentage climbs. Results are cached through <see cref="IFeatureFlagCacheService"/> with
/// a short TTL; a tier edit drops every cached verdict at once. (Deferred — documented: live cache invalidation on
/// a global flag change or a consent change; the TTL bounds staleness meanwhile.)
/// </summary>
public sealed class FeatureFlagService(
    IApplicationDbContext db,
    ICurrentTenantService tenant,
    IFeatureFlagCacheService cache,
    IBillingTierService billingTiers,
    TimeProvider clock
) : IFeatureFlagService
{
    public Task<bool> IsEnabledAsync(string flagKey, CancellationToken ct = default) =>
        tenant.BroadcasterId switch
        {
            { } broadcasterId => IsEnabledForAsync(flagKey, broadcasterId, ct),
            _ => EvaluateGlobalOnlyAsync(flagKey, ct),
        };

    public async Task<bool> IsEnabledForAsync(
        string flagKey,
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        FeatureFlagCacheRead cached = await cache.GetAsync(flagKey, broadcasterId, ct);
        if (cached.Enabled is { } hit)
            return hit;

        FeatureFlagEvaluation eval = await EvaluateAsync(flagKey, broadcasterId, ct);
        await cache.SetAsync(flagKey, broadcasterId, eval.Enabled, cached.Generation, ct);
        return eval.Enabled;
    }

    public async Task<FeatureFlagEvaluation> EvaluateAsync(
        string flagKey,
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        FeatureFlag? flag = await db.FeatureFlags.FirstOrDefaultAsync(f => f.Key == flagKey, ct);
        if (flag is null)
            return new(Exists: false, Enabled: false, Reason: null, RequiredTier: null); // no gate defined

        // 1. An unexpired per-tenant override is the highest-precedence input.
        DateTime now = clock.GetUtcNow().UtcDateTime;
        FeatureFlagOverride? over = await db.FeatureFlagOverrides.FirstOrDefaultAsync(
            o => o.FeatureFlagId == flag.Id && o.BroadcasterId == broadcasterId,
            ct
        );
        if (over is not null && (over.ExpiresAt is null || over.ExpiresAt > now))
            return over.IsEnabled switch
            {
                true => new(true, true, null, null),
                false => new FeatureFlagEvaluation(
                    true,
                    false,
                    FeatureEntitlementReason.Unavailable,
                    null
                ),
            };

        // 2. The gates of the global definition.
        FlagChannel channel = await LoadChannelAsync(flag, broadcasterId, now, ct);
        if (FeatureFlagGates.ClosedGate(flag, channel) is { } reason)
            return new(true, false, reason, null);
        if (!await FeatureFlagGates.TierMetAsync(flag, broadcasterId, billingTiers, ct))
            return new(true, false, FeatureEntitlementReason.RequiresTier, flag.MinTierKey);

        return new(true, true, null, null);
    }

    private async Task<bool> EvaluateGlobalOnlyAsync(string flagKey, CancellationToken ct)
    {
        FeatureFlag? flag = await db.FeatureFlags.FirstOrDefaultAsync(f => f.Key == flagKey, ct);
        return flag is { IsEnabledGlobally: true, RolloutPercentage: 100, RequiresConsent: null };
    }

    /// <summary>Reads the channel only for a flag that a mode or a consent gates; other flags need just the id.</summary>
    private async Task<FlagChannel> LoadChannelAsync(
        FeatureFlag flag,
        Guid broadcasterId,
        DateTime now,
        CancellationToken ct
    )
    {
        List<FlagChannel> found = [];
        if (flag.DeploymentMode is not null || flag.RequiresConsent is not null)
            found = await FeatureFlagGates.LoadChannelsAsync(
                db,
                db.Channels.Where(channel => channel.Id == broadcasterId),
                flag.RequiresConsent is { } consent ? [consent] : [],
                now,
                ct
            );
        return found.FirstOrDefault()
            ?? new FlagChannel(broadcasterId, string.Empty, null, new HashSet<string>());
    }
}
