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
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Moderation.Entities;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The moderation rows about one platform account that find the person through their user row, so a new user of the
/// same person would miss them. A row in a channel of another platform is about a namesake and stays out. A network
/// block is about the person, so it counts for each of their accounts.
/// </summary>
internal sealed class KeptRulings(
    IApplicationDbContext db,
    IReadOnlyList<Guid> userIds,
    string provider,
    string accountId
)
{
    private readonly IQueryable<Channel> _elsewhere = db
        .Channels.IgnoreQueryFilters()
        .Where(channel => channel.Provider != provider);

    public IQueryable<ModerationHistoryEntry> History =>
        db
            .ModerationHistoryEntries.IgnoreQueryFilters()
            .Where(entry =>
                userIds.Contains(entry.SubjectUserId)
                && entry.SubjectTwitchUserId == accountId
                && (
                    entry.Provider == provider
                    || (
                        entry.Provider == null
                        && !_elsewhere.Any(channel => channel.Id == entry.BroadcasterId)
                    )
                )
            );

    public IQueryable<UserModerationHistory> Totals =>
        db
            .UserModerationHistories.IgnoreQueryFilters()
            .Where(total =>
                userIds.Contains(total.SubjectUserId)
                && total.SubjectTwitchUserId == accountId
                && !_elsewhere.Any(channel => channel.Id == total.BroadcasterId)
            );

    public IQueryable<UserTrustScore> Trust =>
        db
            .UserTrustScores.IgnoreQueryFilters()
            .Where(score =>
                userIds.Contains(score.SubjectUserId)
                && score.SubjectTwitchUserId == accountId
                && !_elsewhere.Any(channel => channel.Id == score.BroadcasterId)
            );

    public IQueryable<ModerationEscalationState> Escalations =>
        db
            .ModerationEscalationStates.IgnoreQueryFilters()
            .Where(state =>
                userIds.Contains(state.SubjectUserId)
                && state.SubjectTwitchUserId == accountId
                && !_elsewhere.Any(channel => channel.Id == state.BroadcasterId)
            );

    public IQueryable<NetworkNukeBatch> Nukes =>
        db
            .NetworkNukeBatches.IgnoreQueryFilters()
            .Where(batch =>
                userIds.Contains(batch.TargetUserId!.Value)
                && batch.TargetTwitchUserId == accountId
                && !_elsewhere.Any(channel => channel.Id == batch.OriginBroadcasterId)
            );

    public IQueryable<ViewerReport> Reports =>
        db
            .ViewerReports.IgnoreQueryFilters()
            .Where(report =>
                userIds.Contains(report.ReportedUserId)
                && report.ReportedTwitchUserId == accountId
                && !_elsewhere.Any(channel => channel.Id == report.BroadcasterId)
            );

    public IQueryable<NetworkBlock> Blocks =>
        db.NetworkBlocks.Where(block => userIds.Contains(block.TargetUserId));

    public async Task<bool> AnyAsync(CancellationToken cancellationToken) =>
        await Blocks.AnyAsync(cancellationToken)
        || await History.AnyAsync(cancellationToken)
        || await Totals.AnyAsync(cancellationToken)
        || await Trust.AnyAsync(cancellationToken)
        || await Escalations.AnyAsync(cancellationToken)
        || await Nukes.AnyAsync(cancellationToken)
        || await Reports.AnyAsync(cancellationToken);
}
