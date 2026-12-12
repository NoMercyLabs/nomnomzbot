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

namespace NomNomzBot.Infrastructure.Admin.Diagnostics;

/// <summary>The <c>dispatch</c> section: the channel's last 50 Discord notification dispatches, newest first.</summary>
public sealed class ChannelDispatchDiagnosticSection(IApplicationDbContext db)
    : IChannelDiagnosticSection
{
    private const int RowLimit = 50;

    public string Key => "dispatch";

    public async Task<Result> ReadIntoAsync(
        ChannelDiagnosticRequest request,
        ChannelDiagnosticsDto diagnostics,
        CancellationToken cancellationToken = default
    )
    {
        diagnostics.Dispatch = await db
            .DiscordNotificationDispatches.AsNoTracking()
            .Where(d => d.BroadcasterId == request.BroadcasterId)
            .OrderByDescending(d => d.DispatchedAt)
            .ThenByDescending(d => d.Id)
            .Take(RowLimit)
            .Select(d => new ChannelDiagnosticDispatchDto(
                d.DispatchedAt,
                d.TriggerType,
                d.Status,
                d.Error
            ))
            .ToListAsync(cancellationToken);

        return Result.Success();
    }
}
