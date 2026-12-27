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

using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Billing;

/// <summary>
/// The audit row of one billing action an operator did on one channel: a tier, a badge, a gift or a refund.
/// The caller adds it before its own <c>SaveChangesAsync</c>, so the action and its row are saved together.
/// </summary>
internal static class BillingAudit
{
    public static IamAuditLog Row(
        string action,
        Guid broadcasterId,
        string targetResource,
        Guid? actorUserId,
        string details,
        DateTime now,
        int affectedCount = 1
    ) =>
        new()
        {
            PrincipalId = actorUserId ?? Guid.Empty,
            PrincipalType = IamPrincipalType.Employee,
            Permission = action,
            TargetBroadcasterId = broadcasterId,
            TargetResource = targetResource,
            Justification = $"actor={actorUserId?.ToString() ?? "system"};{details}",
            BreakGlass = false,
            Outcome = IamOutcome.Allowed,
            OccurredAt = now,
            AffectedTenantCount = affectedCount,
        };
}
