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

using NomNomzBot.Domain.Moderation.SpamDefense;

namespace NomNomzBot.Application.Moderation.Dtos;

/// <summary>
/// One knob as the editor needs it: what it is, where it belongs, and what it is bounded to.
/// The words come from the dashboard's string resources, keyed by these. A setting the engine does
/// not read yet carries the slice that wires it and the key for why it has no effect.
/// </summary>
public sealed record SpamSettingDescriptorDto(
    string Key,
    string Group,
    string LabelKey,
    string ExplanationKey,
    string CostKey,
    double? Minimum,
    double? Maximum,
    bool IsToggle,
    string? PendingSlice,
    string? InactiveReasonKey
);

/// <summary>
/// The whole configuration surface in one response: the channel's current values, the metadata to
/// render an editor for them, and the guarantees that have no switch.
///
/// <para>They travel together on purpose. A client that fetched values alone would have to hardcode
/// its own idea of the bounds, and the first time a range moved server-side the form would start
/// rejecting saves it had just accepted.</para>
/// </summary>
public sealed record SpamDefensePolicyDto(
    SpamDefenseSettings Settings,
    IReadOnlyList<SpamSettingDescriptorDto> Catalogue,
    IReadOnlyList<SpamInvariantDto> Invariants,
    DateTime? EnforcementEligibleAt,
    bool IsPinned
);

/// <summary>A protection the operator gets for free and cannot turn off.</summary>
public sealed record SpamInvariantDto(string Decision, string GuaranteeKey);

/// <summary>
/// One recorded verdict, for the review queue. <paramref name="HeldBy"/> is only for an undone one: what still
/// bans the account, <c>mass_ban</c> or <c>network_nuke</c>.
/// </summary>
public sealed record SpamDetectionDto(
    Guid Id,
    string SubjectPlatformUserId,
    string SubjectDisplayName,
    string Provider,
    string MessageId,
    string MessageText,
    string Signals,
    SpamConfidence Confidence,
    SpamTrustTier Tier,
    SpamOutcome Outcome,
    SpamOutcome WouldHaveBeen,
    bool WasDryRun,
    string Reason,
    DateTime? OverturnedAt,
    DateTime DetectedAt,
    string? HeldBy
);

/// <summary>
/// One correlated cohort, for the Campaigns surface.
///
/// <para><see cref="ReversedAt"/> null and <see cref="RestoredAccountCount"/> zero means no reversal was
/// ever attempted; <see cref="ReversedAt"/> null with <see cref="RestoredAccountCount"/> positive or
/// <see cref="RestorationFailedAccountIds"/> non-empty means an attempt fell short of every actioned
/// account; <see cref="ReversedAt"/> set means every actioned account came back. Three distinct,
/// legible states — a partial restore must never be indistinguishable from either extreme.</para>
/// </summary>
public sealed record SpamCampaignDto(
    Guid Id,
    string Skeleton,
    CohortVerdict Verdict,
    int QualificationCount,
    int ActionableCount,
    int ActionedCount,
    double NoStandingShare,
    bool MayContributeToNetwork,
    DateTime? ReversedAt,
    string? ReversalReason,
    string? ReversedByActorId,
    int RestoredAccountCount,
    string RestorationFailedAccountIds,
    DateTime FirstSeenAt,
    DateTime LastSeenAt
);

/// <summary>
/// One follow-bot block, for the Follow-bot blocks surface. <paramref name="Indicators"/> is what makes
/// the block reviewable — a block whose reason cannot be shown is one nobody can judge.
/// <paramref name="HeldBy"/> is only for a restored one: what still bans the account, <c>mass_ban</c> or
/// <c>network_nuke</c>.
/// </summary>
public sealed record FollowBotBlockDto(
    Guid Id,
    Guid BatchId,
    string SubjectPlatformUserId,
    string SubjectUsername,
    string Indicators,
    int BatchExamined,
    DateTime? RestoredAt,
    DateTime BlockedAt,
    bool WasDryRun,
    string? HeldBy
);

/// <summary>
/// What restoring a follow-bot batch really did. <paramref name="Failed"/> accounts are still blocked or
/// banned; <paramref name="RefusalReason"/> is the first answer the platform gave for one of them.
/// <paramref name="Held"/> of the restored accounts stay banned, because a mass ban or network nuke holds them.
/// </summary>
public sealed record FollowBotRestoreDto(int Restored, int Failed, int Held, string? RefusalReason);
