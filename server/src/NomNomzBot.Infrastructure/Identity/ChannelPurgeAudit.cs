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

using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Identity.Entities;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>The audit rows a channel purge writes: the channel, the time and the row count per table.</summary>
internal static class ChannelPurgeAudit
{
    public const string RequestType = "channel_purge";
    public const string Completed = "completed";
    public const string Failed = "failed";
    public const string PaidPlanRunning = "paid_plan_running";

    /// <summary>A one-way hash of the channel's id on its platform.</summary>
    public static string HashOf(string provider, string externalChannelId) =>
        Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes($"{provider}:{externalChannelId}"))
        );

    public static ComplianceAuditLog NewRow(
        Guid channelId,
        string provider,
        string externalChannelId,
        string outcome,
        Dictionary<string, int> rowsPerTable,
        DateTime now
    ) =>
        new()
        {
            RequestType = RequestType,
            SubjectIdHash = HashOf(provider, externalChannelId),
            BroadcasterId = channelId,
            RequestedBy = "system",
            TablesAffected = [.. rowsPerTable.Select(entry => $"{entry.Key}: {entry.Value}")],
            RowsAffected = rowsPerTable.Values.Sum(),
            Outcome = outcome,
            CompletedAt = now,
            CreatedAt = now,
        };

    public static IQueryable<ComplianceAuditLog> CompletedPurges(this IApplicationDbContext db) =>
        db
            .ComplianceAuditLogs.AsNoTracking()
            .Where(row => row.RequestType == RequestType && row.Outcome == Completed);
}
