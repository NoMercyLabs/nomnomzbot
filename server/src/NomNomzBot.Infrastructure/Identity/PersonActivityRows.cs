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

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// What a person left in the speech, media share and moderation queues. The rows go, except the speech usage: a
/// channel's character budget counts those, so they stay without the person and their words.
/// </summary>
internal sealed class PersonActivityRows(
    IApplicationDbContext db,
    Guid userId,
    IReadOnlyList<PersonAccount> accounts
)
{
    public async Task<int> CountAsync(CancellationToken cancellationToken) =>
        await PersonRows.Of(db.UserTtsVoices, userId, accounts).CountAsync(cancellationToken)
        + await PersonRows.Of(db.TtsUsageRecords, userId, accounts).CountAsync(cancellationToken)
        + await PersonRows
            .Of(db.TtsApprovalQueueEntries, userId, accounts)
            .CountAsync(cancellationToken)
        + await PersonRows.Of(db.MediaShareRequests, userId, accounts).CountAsync(cancellationToken)
        + await PersonRows
            .Of(db.ModerationQueueItems, userId, accounts)
            .CountAsync(cancellationToken);

    /// <summary>Erases at once, past the soft delete, and returns the row count per table.</summary>
    public async Task<IReadOnlyList<(string Table, int Rows)>> EraseAsync(
        string erasedUserId,
        CancellationToken cancellationToken
    ) =>
        [
            ("UserTtsVoices", await DeleteAsync(db.UserTtsVoices, cancellationToken)),
            (
                "TtsUsageRecords",
                await PersonRows
                    .Of(db.TtsUsageRecords, userId, accounts)
                    .ExecuteUpdateAsync(
                        usage =>
                            usage
                                .SetProperty(row => row.UserId, erasedUserId)
                                .SetProperty(row => row.Text, (string?)null),
                        cancellationToken
                    )
            ),
            (
                "TtsApprovalQueueEntries",
                await DeleteAsync(db.TtsApprovalQueueEntries, cancellationToken)
            ),
            ("MediaShareRequests", await DeleteAsync(db.MediaShareRequests, cancellationToken)),
            ("ModerationQueueItems", await DeleteAsync(db.ModerationQueueItems, cancellationToken)),
        ];

    private Task<int> DeleteAsync<TRow>(DbSet<TRow> table, CancellationToken cancellationToken)
        where TRow : class =>
        PersonRows.Of(table, userId, accounts).ExecuteDeleteAsync(cancellationToken);
}
