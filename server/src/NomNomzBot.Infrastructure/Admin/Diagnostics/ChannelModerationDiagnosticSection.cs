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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Admin.Diagnostics;
using NomNomzBot.Application.Admin.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Moderation.Entities;

namespace NomNomzBot.Infrastructure.Admin.Diagnostics;

/// <summary>The <c>moderation</c> section: the channel's last 50 spam detections, newest first. A viewer's message
/// text and name stay out of the answer.</summary>
public sealed class ChannelModerationDiagnosticSection(IApplicationDbContext db)
    : IChannelDiagnosticSection
{
    private const int RowLimit = 50;

    public string Key => "moderation";

    public async Task<Result> ReadIntoAsync(
        ChannelDiagnosticRequest request,
        ChannelDiagnosticsDto diagnostics,
        CancellationToken cancellationToken = default
    )
    {
        List<SpamDetection> rows = await db
            .SpamDetections.AsNoTracking()
            .Where(d => d.BroadcasterId == request.BroadcasterId)
            .OrderByDescending(d => d.DetectedAt)
            .ThenByDescending(d => d.Id)
            .Take(RowLimit)
            .ToListAsync(cancellationToken);

        diagnostics.Moderation = rows.Select(d => new ChannelDiagnosticModerationDto(
                d.DetectedAt,
                d.Provider,
                d.Signals,
                d.Confidence.ToString(),
                d.Tier.ToString(),
                d.Outcome.ToString(),
                d.WouldHaveBeen.ToString(),
                d.WasDryRun,
                d.Reason,
                d.OverturnedAt is not null
            ))
            .ToList();

        return Result.Success();
    }
}
