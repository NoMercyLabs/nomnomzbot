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

using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;

namespace NomNomzBot.Application.Economy.Services;

/// <summary>
/// Pooled cross-channel savings jars (economy.md §3.7). Every mutation enforces the membership predicate — the
/// acting channel must hold an accepted membership in the jar — before any balance change (the cross-tenant
/// guard). Caps bound how much a partner can contribute or withdraw.
/// </summary>
public interface ISavingsJarService
{
    /// <summary>Creates a jar owned by the channel + its owner membership in one step.</summary>
    Task<Result<SavingsJarDto>> CreateJarAsync(
        Guid broadcasterId,
        CreateSavingsJarRequest request,
        CancellationToken ct = default
    );

    Task<Result<SavingsJarDto>> GetJarAsync(
        Guid broadcasterId,
        Guid jarId,
        CancellationToken ct = default
    );

    /// <summary>Jars this channel owns or has an accepted membership in.</summary>
    Task<Result<IReadOnlyList<SavingsJarDto>>> ListJarsForChannelAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );

    /// <summary>Owner-only partial update of a jar's own fields (name/description/goal/icon/open/cap).
    /// <c>FORBIDDEN</c> for anyone but the owning channel.</summary>
    Task<Result<SavingsJarDto>> UpdateJarAsync(
        Guid broadcasterId,
        Guid jarId,
        UpdateSavingsJarRequest request,
        CancellationToken ct = default
    );

    /// <summary>Owner-only permanent delete of a jar (soft delete). <c>FORBIDDEN</c> for anyone but the
    /// owning channel; does not touch member balances, which already moved when contributed/withdrawn.</summary>
    Task<Result> DeleteJarAsync(Guid broadcasterId, Guid jarId, CancellationToken ct = default);

    /// <summary>
    /// The real, counted blast radius of deleting this jar (S-CONSEQ): the other member channels who lose
    /// access and the recorded movement history that stops being reachable through the jar. Returns a
    /// failure when the jar does not exist or the caller is not its owner.
    /// </summary>
    Task<Result<BlastRadiusDto>> GetDeleteJarBlastRadiusAsync(
        Guid broadcasterId,
        Guid jarId,
        CancellationToken ct = default
    );

    /// <summary>Owner invites a partner channel (creates a pending membership). <c>JAR_MEMBERSHIP_REQUIRED</c> if not owner.</summary>
    Task<Result<SavingsJarMembershipDto>> InviteChannelAsync(
        Guid broadcasterId,
        InviteChannelRequest request,
        CancellationToken ct = default
    );

    /// <summary>The invites this channel has not accepted yet, by jar name.</summary>
    Task<Result<IReadOnlyList<PendingJarInviteDto>>> ListPendingInvitesAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );

    /// <summary>The invited channel accepts its own pending membership (mutual-consent federation).</summary>
    Task<Result<SavingsJarMembershipDto>> AcceptMembershipAsync(
        Guid broadcasterId,
        Guid membershipId,
        CancellationToken ct = default
    );

    /// <summary>Owner or the member itself revokes a membership.</summary>
    Task<Result> RevokeMembershipAsync(
        Guid broadcasterId,
        Guid membershipId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Contributes a viewer's currency into the jar: verifies membership + jar open (<c>JAR_NOT_OPEN</c>) +
    /// the per-stream contribution cap (<c>JAR_CAP_EXCEEDED</c>), debits the viewer (<c>INSUFFICIENT_FUNDS</c>
    /// bubbles), increments the jar balance, records an audited movement, and fires the contribution + goal
    /// events.
    /// </summary>
    Task<Result<JarMovementDto>> ContributeAsync(
        Guid broadcasterId,
        JarContributeRequest request,
        CancellationToken ct = default
    );

    /// <summary>
    /// Withdraws from the jar back to a channel account: verifies membership + withdrawal caps
    /// (<c>JAR_CAP_EXCEEDED</c>) + jar balance, decrements the jar, credits the account, and records the movement.
    /// </summary>
    Task<Result<JarMovementDto>> WithdrawAsync(
        Guid broadcasterId,
        JarWithdrawRequest request,
        CancellationToken ct = default
    );

    /// <summary>
    /// The same withdrawal as <see cref="WithdrawAsync"/>, at most once per <paramref name="eventId"/>: a second
    /// call pays nothing, leaves the jar as it was and returns ALREADY_RECORDED.
    /// </summary>
    Task<Result<JarMovementDto>> WithdrawOnceAsync(
        Guid broadcasterId,
        JarWithdrawRequest request,
        Guid eventId,
        CancellationToken ct = default
    );

    Task<Result<PagedList<JarMovementDto>>> GetJarHistoryAsync(
        Guid broadcasterId,
        Guid jarId,
        PaginationParams pagination,
        CancellationToken ct = default
    );
}
