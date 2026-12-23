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
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Supporters.Entities;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// What a person left in the speech, media share and moderation queues, and typed with a command, a reward, a
/// purchase or a tip. The rows go, except the ones a channel counts (speech usage, redemptions, commands,
/// purchases, tips): those stay without the person's words.
/// </summary>
internal sealed class PersonActivityRows(
    IApplicationDbContext db,
    Guid userId,
    IReadOnlyList<PersonAccount> accounts
)
{
    private const string EmptyPayload = "{}";

    public async Task<int> CountAsync(
        string erasedDisplayName,
        CancellationToken cancellationToken
    ) =>
        await PersonRows.Of(db.UserTtsVoices, userId, accounts).CountAsync(cancellationToken)
        + await PersonRows.Of(db.TtsUsageRecords, userId, accounts).CountAsync(cancellationToken)
        + await PersonRows
            .Of(db.TtsApprovalQueueEntries, userId, accounts)
            .CountAsync(cancellationToken)
        + await PersonRows.Of(db.MediaShareRequests, userId, accounts).CountAsync(cancellationToken)
        + await PersonRows
            .Of(db.ModerationQueueItems, userId, accounts)
            .CountAsync(cancellationToken)
        + await PersonRows.Of(db.Redemptions, userId, accounts).CountAsync(cancellationToken)
        + await CommandWords().CountAsync(cancellationToken)
        + await PurchaseWords().CountAsync(cancellationToken)
        + await Tips(erasedDisplayName).CountAsync(cancellationToken)
        + await PersonRows.Of(db.WatchStreaks, userId, accounts).CountAsync(cancellationToken);

    /// <summary>Erases at once, past the soft delete, and returns the row count per table.</summary>
    public async Task<IReadOnlyList<(string Table, int Rows)>> EraseAsync(
        string erasedUserId,
        string erasedDisplayName,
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
            (
                "Redemptions",
                await PersonRows
                    .Of(db.Redemptions, userId, accounts)
                    .ExecuteUpdateAsync(
                        redemption =>
                            redemption
                                .SetProperty(row => row.UserId, erasedUserId)
                                .SetProperty(row => row.UserDisplayName, erasedDisplayName)
                                .SetProperty(row => row.UserInput, (string?)null),
                        cancellationToken
                    )
            ),
            (
                "CommandUsages",
                await CommandWords()
                    .ExecuteUpdateAsync(
                        usage => usage.SetProperty(row => row.ArgsSnapshot, (string?)null),
                        cancellationToken
                    )
            ),
            (
                "CatalogPurchases",
                await PurchaseWords()
                    .ExecuteUpdateAsync(
                        purchase => purchase.SetProperty(row => row.InputArgs, (string?)null),
                        cancellationToken
                    )
            ),
            (
                "SupporterEvents",
                await Tips(erasedDisplayName)
                    .ExecuteUpdateAsync(
                        tip =>
                            tip.SetProperty(row => row.SupporterDisplayName, erasedDisplayName)
                                .SetProperty(row => row.MessageText, (string?)null)
                                .SetProperty(row => row.PayloadJson, EmptyPayload),
                        cancellationToken
                    )
            ),
            ("WatchStreaks", await DeleteAsync(db.WatchStreaks, cancellationToken)),
        ];

    private IQueryable<CommandUsage> CommandWords() =>
        PersonRows
            .Of(db.CommandUsages, userId, accounts)
            .Where(usage => usage.ArgsSnapshot != null);

    private IQueryable<CatalogPurchase> PurchaseWords() =>
        PersonRows
            .Of(db.CatalogPurchases, userId, accounts)
            .Where(purchase => purchase.InputArgs != null);

    // The row keeps its link to the person, so an already erased one must not count again.
    private IQueryable<SupporterEvent> Tips(string erasedDisplayName) =>
        PersonRows
            .Of(db.SupporterEvents, userId, accounts)
            .Where(tip =>
                tip.MessageText != null
                || tip.SupporterDisplayName != erasedDisplayName
                || tip.PayloadJson != EmptyPayload
            );

    private Task<int> DeleteAsync<TRow>(DbSet<TRow> table, CancellationToken cancellationToken)
        where TRow : class =>
        PersonRows.Of(table, userId, accounts).ExecuteDeleteAsync(cancellationToken);
}
