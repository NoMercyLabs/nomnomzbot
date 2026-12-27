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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Billing;

namespace NomNomzBot.Application.Contracts.Billing;

/// <summary>
/// The one write-path seam every <c>LimitedResourceRegistry</c> entry goes through (S-BUDGETS-a). Callers pass
/// the REAL resulting count (a true row count, or a true requested-list-length) — never an estimate — and get
/// back whether it fits. NEAR_FREE resources are checked against the registry's uniform safety baseline
/// (self-host included, never tier-scaled); COST_DRIVING resources delegate to
/// <see cref="IBillingTierService"/> (self-host resolves to unlimited there).
/// </summary>
public interface IResourceQuotaService
{
    /// <summary>
    /// Checks whether <paramref name="resultingCount"/> — the count/length AFTER the create/update under
    /// evaluation — still fits the resource's limit. Does not mutate state; the caller decides whether to
    /// proceed with the write.
    /// </summary>
    Task<Result<QuotaCheckDto>> CheckAsync(
        Guid broadcasterId,
        string limitKey,
        long resultingCount,
        CancellationToken ct = default
    );

    /// <summary>
    /// The real current row count for a NEAR_FREE, row-counted resource — the SAME count a write path computes
    /// right before calling <see cref="CheckAsync"/> with <c>count + 1</c>. Callers on the write path (create
    /// flows in <c>CommandService</c>/<c>TimerManagementService</c>/<c>EventResponseService</c>) and the
    /// read-only usage report (S-BUDGETS-b1) both go through this single method so the two can never disagree.
    /// <c>response_variations_per_trigger</c> is capped per trigger, so its count is the command or timer with
    /// the most variations. Fails <c>NOT_SUPPORTED</c> for a key with no live count (a monthly counter, or a cap
    /// on one message).
    /// </summary>
    Task<Result<long>> GetCurrentCountAsync(
        Guid broadcasterId,
        string limitKey,
        CancellationToken ct = default
    );

    /// <summary>
    /// The full truthful usage report across every <c>LimitedResourceRegistry</c> entry — live counts via
    /// <see cref="GetCurrentCountAsync"/>, monthly counters via <c>IUsageMeteringService.CheckAsync</c>, the same
    /// check that refuses the next use (S-BUDGETS-b1). Drives <c>GET .../billing/limits</c>.
    /// </summary>
    Task<Result<IReadOnlyList<ResourceUsageDto>>> GetUsageReportAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );
}
