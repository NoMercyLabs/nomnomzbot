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
using NomNomzBot.Application.Moderation.Dtos;

namespace NomNomzBot.Application.Moderation.Services;

/// <summary>A lockdown somebody asks for, from the dashboard or from a pipeline step.</summary>
public static class ManualLockdown
{
    /// <summary>
    /// Tightens the room by hand. A reason and at least one control are required: the log must say why, and a
    /// lockdown that tightens nothing would report success while it protects nobody.
    /// </summary>
    public static async Task<Result<LockdownWindowStatus>> EngageByHandAsync(
        this ILockdownService lockdown,
        Guid broadcasterId,
        EngageLockdownRequest request,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
            return Result.Failure<LockdownWindowStatus>(
                "A reason is required.",
                "VALIDATION_FAILED"
            );
        if (request.Controls is not { Count: > 0 })
            return Result.Failure<LockdownWindowStatus>(
                "Name at least one control to tighten.",
                "VALIDATION_FAILED"
            );

        return await lockdown.EngageAsync(
            broadcasterId,
            request.Platform,
            $"manual: {request.Reason.Trim()}",
            request.Controls.ToList(),
            ct
        );
    }
}
