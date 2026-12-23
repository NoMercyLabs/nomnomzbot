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

namespace NomNomzBot.Application.Identity.Dtos;

/// <summary>
/// One tenant row for the operator console: a PERSON who joined the system (stream-admin.md §4 Platform admin).
/// A streamer carries their main <see cref="Channel"/> and all their <see cref="Channels"/>, one per platform,
/// main first; a viewer who signed in and linked platforms has none.
/// <paramref name="Kind"/> is <c>streamer</c> | <c>viewer</c>; <paramref name="Platforms"/> are the lower-case
/// provider keys of the linked accounts; <paramref name="LastActive"/> is the user's last-seen time.
/// </summary>
public sealed record AdminTenantDto(
    Guid UserId,
    string DisplayName,
    string Login,
    string Kind,
    IReadOnlyList<string> Platforms,
    DateTime? LastActive,
    DateTime CreatedAt,
    AdminTenantChannelDto? Channel,
    IReadOnlyList<AdminTenantChannelDto> Channels
);

/// <summary>The channel state inside a streamer's <see cref="AdminTenantDto"/> row.</summary>
public sealed record AdminTenantChannelDto(
    Guid BroadcasterId,
    string Name,
    string Status,
    string BillingTierKey,
    bool IsLive,
    bool IsOnboarded,
    DateTime? SuspendedAt,
    string Provider
);

/// <summary>
/// One person who belongs to a tenant, for the operator's act-as picker: the owner, a management member, a
/// community member or a viewer the channel has seen. <paramref name="Relation"/> is <c>owner</c>,
/// <c>manager</c>, <c>community</c> or <c>viewer</c>; the role and standing are NAMES, never numbered levels.
/// </summary>
public sealed record TenantMemberDto(
    Guid UserId,
    string Username,
    string DisplayName,
    string? ProfileImageUrl,
    string Relation,
    string? ManagementRole,
    string? CommunityStanding
);

/// <summary>Tenant detail for the operator console — status, tier, owner, counts (stream-admin.md §4).</summary>
public sealed record AdminTenantDetailDto(
    Guid Id,
    string Name,
    string TwitchChannelId,
    string Status,
    string? SuspendedReason,
    string BillingTierKey,
    string DeploymentMode,
    Guid OwnerUserId,
    string OwnerDisplayName,
    int MembershipCount,
    DateTime CreatedAt,
    DateTime? SuspendedAt
);

/// <summary>
/// Tenant-list filters (stream-admin.md §4). <c>Search</c> matches login, display name or channel name;
/// <c>Kind</c> is <c>streamer</c> | <c>viewer</c>; <c>Status</c> and <c>IsLive</c> apply to the channel, so they
/// leave viewers out.
/// </summary>
public sealed record AdminTenantQuery(string? Search, string? Status, bool? IsLive, string? Kind);

/// <summary><c>NewStatus</c> is <c>suspended</c> | <c>platform_banned</c> (stream-admin.md §4).</summary>
public sealed record SuspendTenantRequest(string NewStatus, string Reason);

/// <summary>Request for audited support access to one tenant (stream-admin.md §4).</summary>
public sealed record BeginTenantAccessRequest(
    string Justification,
    bool BreakGlass,
    DateTime? ExpiresAt
);

/// <summary>An audited support-access grant — a time-boxed, tenant-narrowed role assignment (stream-admin.md §4).</summary>
public sealed record TenantAccessGrantDto(
    Guid Id,
    Guid PrincipalId,
    Guid TargetBroadcasterId,
    string Justification,
    bool BreakGlass,
    DateTime GrantedAt,
    DateTime? ExpiresAt,
    DateTime? RevokedAt
);

/// <summary>
/// Request to begin an act-as impersonation of a registered user — justification is mandatory, and
/// <see cref="AccessGrantId"/> must name an OPEN support-access grant (<see cref="BeginTenantAccessRequest"/>)
/// belonging to the caller: minting is refused without one (S089a stream-admin.md §4).
/// </summary>
public sealed record ImpersonateUserRequest(Guid AccessGrantId, string Justification);

/// <summary>
/// The minted act-as token for an impersonation session: an access-only JWT carrying the TARGET user's
/// identity + roles (never the operator's), its expiry (clamped to the backing support session's remaining
/// time), the session id to end it with, and the impersonated user's profile (stream-admin.md §4).
/// </summary>
public sealed record ImpersonationTokenDto(
    string AccessToken,
    DateTime ExpiresAt,
    Guid SessionId,
    UserDto User
);

/// <summary>
/// What a signature-valid act-as token names: the impersonated user (<c>sub</c>), the support-access grant
/// it runs under (<c>sid</c>) and the operator behind it (<c>act</c>, non-authoritative).
/// </summary>
public sealed record ActAsTokenClaims(Guid SubjectUserId, Guid AccessGrantId, string ActorUserId);

/// <summary>Plane-C audit-log search filters (stream-admin.md §4).</summary>
public sealed record AuditSearchQuery(
    Guid? PrincipalId,
    Guid? TargetBroadcasterId,
    string? Permission,
    string? Outcome,
    DateTime? From,
    DateTime? To
);

/// <summary>One Plane-C audit row for the operator console (stream-admin.md §4).</summary>
public sealed record IamAuditEntryDto(
    long Id,
    Guid PrincipalId,
    string PrincipalType,
    string Permission,
    Guid? TargetBroadcasterId,
    string? TargetResource,
    string? Justification,
    bool BreakGlass,
    string Outcome,
    DateTime OccurredAt
);

/// <summary>Body for setting a per-tenant quota exception (S-ADMIN-3). <c>LimitValue = -1</c> means unlimited.</summary>
public sealed record SetTenantLimitOverrideRequest(
    string LimitKey,
    long LimitValue,
    string Reason,
    DateTime? ExpiresAt
);

/// <summary>One live per-tenant quota exception, for the operator console.</summary>
public sealed record TenantLimitOverrideDto(
    Guid Id,
    Guid BroadcasterId,
    string LimitKey,
    long LimitValue,
    string Reason,
    Guid GrantedByPrincipalId,
    DateTime CreatedAt,
    DateTime? ExpiresAt
);

/// <summary>
/// Outcome of an operator-forced re-application of pending EF Core migrations (S-ADMIN-3) — a database-wide
/// recovery lever, not a per-tenant DDL operation (the schema is shared). Reports what was pending
/// immediately before the call and what is still pending immediately after, so a caller can tell a genuine
/// "already up to date" from a real apply.
/// </summary>
public sealed record TenantRemigrationResultDto(
    IReadOnlyList<string> MigrationsAppliedThisCall,
    IReadOnlyList<string> StillPending
);
