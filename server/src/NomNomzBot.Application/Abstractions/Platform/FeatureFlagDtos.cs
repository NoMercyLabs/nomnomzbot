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

namespace NomNomzBot.Application.Abstractions.Platform;

/// <summary>A feature flag's global definition (admin view).</summary>
public sealed record FeatureFlagDto(
    string Key,
    string? Description,
    bool IsEnabledGlobally,
    int RolloutPercentage,
    string? MinTierKey,
    string? RequiresConsent,
    string? DeploymentMode
);

/// <summary>Create-or-update a flag's global definition (rollout-updates §5 ramp controls).</summary>
public sealed record SetFeatureFlagRequest(
    string Key,
    string? Description,
    bool IsEnabledGlobally,
    int RolloutPercentage,
    string? MinTierKey = null,
    string? RequiresConsent = null,
    string? DeploymentMode = null
);

/// <summary>Set a per-tenant override (the internal/beta opt-in or per-channel kill-switch).</summary>
public sealed record SetFeatureFlagOverrideRequest(
    bool IsEnabled,
    string? Reason = null,
    DateTime? ExpiresAt = null
);

/// <summary>
/// One per-tenant override as the admin console reads it back: which flag, which channel (by id and by
/// name, so the operator recognises it), the forced state, and the reason and expiry the writer gave.
/// </summary>
public sealed record FeatureFlagOverrideDto(
    string FlagKey,
    Guid BroadcasterId,
    string ChannelName,
    bool IsEnabled,
    string? Reason,
    DateTime? ExpiresAt,
    DateTime UpdatedAt
);

/// <summary>
/// The counted reach of a flag change, shown to the operator before it is saved. A channel counts only when
/// the change turns the flag on or off for it. A channel with an unexpired override never counts.
/// </summary>
/// <param name="TenantsAffected">Real, counted number of active channels whose state changes.</param>
/// <param name="SampleChannelNames">Up to 5 channel names from that set, so the operator recognises who is affected.</param>
public sealed record FeatureFlagBlastRadiusDto(
    int TenantsAffected,
    IReadOnlyList<string> SampleChannelNames
);
