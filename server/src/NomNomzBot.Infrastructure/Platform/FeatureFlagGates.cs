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

using System.Text;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Platform;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Infrastructure.Billing;

namespace NomNomzBot.Infrastructure.Platform;

/// <summary>What the flag gates read of one channel. <c>Consents</c> holds only the consent types asked for.</summary>
internal sealed record FlagChannel(
    Guid Id,
    string Name,
    string? DeploymentMode,
    IReadOnlySet<string> Consents
);

/// <summary>
/// The gates of a flag's global definition (rollout-updates §5), below the per-channel override: global toggle,
/// rollout share, deployment mode, consent, then the tier floor. The evaluation and the admin preview both read
/// these, so the count shown before a save is the set of channels the save really changes.
/// </summary>
internal static class FeatureFlagGates
{
    public const string SaasOnly = "saas";
    public const string SelfHostOnly = "self_host";

    /// <summary>
    /// Reads the channels with the live consents of each channel's owner. The owner's answer for the channel itself
    /// wins over their platform-wide answer, so a withdrawal on one channel is never overruled.
    /// </summary>
    public static async Task<List<FlagChannel>> LoadChannelsAsync(
        IApplicationDbContext db,
        IQueryable<Channel> channels,
        IReadOnlyCollection<string> consentTypes,
        DateTime now,
        CancellationToken ct
    )
    {
        List<ChannelRow> rows = await channels
            .Select(channel => new ChannelRow(
                channel.Id,
                channel.Name,
                channel.DeploymentMode,
                channel.OwnerUserId
            ))
            .ToListAsync(ct);

        List<ConsentRecord> records = [];
        if (consentTypes.Count > 0)
            records = await db
                .ConsentRecords.AsNoTracking()
                .Where(record =>
                    consentTypes.Contains(record.ConsentType)
                    && channels.Any(channel =>
                        channel.OwnerUserId == record.SubjectUserId
                        && (record.BroadcasterId == null || record.BroadcasterId == channel.Id)
                    )
                )
                .ToListAsync(ct);
        ILookup<Guid, ConsentRecord> byOwner = records.ToLookup(record => record.SubjectUserId);

        return
        [
            .. rows.Select(row => new FlagChannel(
                row.Id,
                row.Name,
                row.DeploymentMode,
                LiveConsents(byOwner[row.OwnerUserId], row.Id, now)
            )),
        ];
    }

    /// <summary>The first closed gate before the tier floor, as a <see cref="FeatureEntitlementReason"/>; null = all open.</summary>
    public static string? ClosedGate(FeatureFlag flag, FlagChannel channel)
    {
        if (!flag.IsEnabledGlobally)
            return FeatureEntitlementReason.Unavailable;
        if (flag.RolloutPercentage < 100 && Bucket(channel.Id, flag.Key) >= flag.RolloutPercentage)
            return FeatureEntitlementReason.Unavailable;
        if (!DeploymentModeMatches(flag.DeploymentMode, channel.DeploymentMode))
            return FeatureEntitlementReason.Deployment;
        if (flag.RequiresConsent is { } consent && !channel.Consents.Contains(consent))
            return FeatureEntitlementReason.Unavailable;
        return null;
    }

    /// <summary>The channel's active tier ranks at or above the flag's minimum; an unreadable tier fails closed.</summary>
    public static async Task<bool> TierMetAsync(
        FeatureFlag flag,
        Guid broadcasterId,
        IBillingTierService billingTiers,
        CancellationToken ct
    )
    {
        if (flag.MinTierKey is null)
            return true;

        Result<bool> atLeast = await billingTiers.IsTierAtLeastAsync(
            broadcasterId,
            flag.MinTierKey,
            ct
        );
        return atLeast is { IsSuccess: true, Value: true };
    }

    private static HashSet<string> LiveConsents(
        IEnumerable<ConsentRecord> ownerRecords,
        Guid broadcasterId,
        DateTime now
    ) =>
        ownerRecords
            .Where(record => record.BroadcasterId is null || record.BroadcasterId == broadcasterId)
            .GroupBy(record => record.ConsentType, StringComparer.Ordinal)
            .Select(answers => answers.OrderBy(record => record.BroadcasterId is null).First())
            .Where(record =>
                record is { Status: "granted", WithdrawnAt: null }
                && (record.ExpiresAt is null || record.ExpiresAt > now)
            )
            .Select(record => record.ConsentType)
            .ToHashSet(StringComparer.Ordinal);

    private static bool DeploymentModeMatches(string? required, string? channelMode) =>
        required switch
        {
            SaasOnly => !EffectiveTierRule.IsSelfHost(channelMode),
            SelfHostOnly => EffectiveTierRule.IsSelfHost(channelMode),
            _ => true,
        };

    /// <summary>Stable 0–99 bucket from an FNV-1a hash of <c>BroadcasterId:Key</c> (process-independent).</summary>
    private static int Bucket(Guid broadcasterId, string flagKey)
    {
        byte[] input = Encoding.UTF8.GetBytes($"{broadcasterId}:{flagKey}");
        uint hash = 2166136261u; // FNV offset basis
        foreach (byte b in input)
        {
            hash ^= b;
            hash *= 16777619u; // FNV prime
        }
        return (int)(hash % 100u);
    }

    private sealed record ChannelRow(
        Guid Id,
        string Name,
        string? DeploymentMode,
        Guid OwnerUserId
    );
}
