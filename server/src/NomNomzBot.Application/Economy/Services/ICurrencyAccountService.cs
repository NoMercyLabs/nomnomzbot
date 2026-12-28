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
using NomNomzBot.Application.DTOs.Economy;

namespace NomNomzBot.Application.Economy.Services;

/// <summary>
/// Wallets, balance, and the append-only ledger (economy.md §3.2) — the core mutation surface. Every balance
/// change goes through <see cref="PostLedgerEntryAsync"/>, the single atomic primitive.
/// </summary>
public interface ICurrencyAccountService
{
    /// <summary>Gets the viewer's wallet, lazily creating it (Balance = StartingBalance, one seed entry) if absent.</summary>
    Task<Result<CurrencyAccountDto>> GetOrCreateAccountAsync(
        Guid broadcasterId,
        Guid viewerUserId,
        CancellationToken ct = default
    );

    /// <summary>The viewer's current balance (the wallet projection).</summary>
    Task<Result<long>> GetBalanceAsync(
        Guid broadcasterId,
        Guid viewerUserId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Paginated wallet list for the channel (balances table), highest balance first. A search keeps the
    /// viewers whose display name holds that text, in any letter case.
    /// </summary>
    Task<Result<PagedList<CurrencyAccountDto>>> ListAccountsAsync(
        Guid broadcasterId,
        PaginationParams pagination,
        string? search = null,
        CancellationToken ct = default
    );

    /// <summary>
    /// The atomic mutation primitive. In one transaction: guards (frozen → ACCOUNT_FROZEN, currency disabled →
    /// CURRENCY_DISABLED, credit over cap → MAX_BALANCE_EXCEEDED, debit below zero → INSUFFICIENT_FUNDS); draws
    /// a gap-free <c>TenantPosition</c>; appends one ledger entry with its <c>BalanceAfter</c>; updates the
    /// wallet projection; commits; publishes Currency(Credited|Debited)Event + LedgerEntryRecordedEvent. A
    /// returned game bet (a positive refund_game) passes the frozen, disabled and cap guards.
    /// </summary>
    Task<Result<CurrencyLedgerEntryDto>> PostLedgerEntryAsync(
        Guid broadcasterId,
        PostLedgerEntryCommand command,
        CancellationToken ct = default
    );

    /// <summary>
    /// Moves points and writes the record they belong to in one transaction: both are saved, or neither. A
    /// failed result or an exception undoes everything. The ledger events go out after the commit. The step can
    /// run again after a lost connection, so it publishes nothing itself, and it never holds another such step.
    /// </summary>
    Task<Result<T>> InOneStepAsync<T>(
        Func<CancellationToken, Task<Result<T>>> step,
        CancellationToken ct = default
    );

    /// <summary>
    /// The same atomic write as <see cref="PostLedgerEntryAsync"/> for points from the past: it publishes no
    /// event at all. An entry that is already recorded for the event returns ALREADY_RECORDED.
    /// </summary>
    Task<Result<CurrencyLedgerEntryDto>> PostSilentLedgerEntryAsync(
        Guid broadcasterId,
        PostLedgerEntryCommand command,
        CancellationToken ct = default
    );

    /// <summary>Moves <c>Amount</c> (&gt; 0) between two accounts as a linked debit + credit pair in one transaction.</summary>
    Task<Result<TransferResultDto>> TransferAsync(
        Guid broadcasterId,
        TransferCommand command,
        CancellationToken ct = default
    );

    /// <summary>
    /// The same move as <see cref="TransferAsync"/>, at most once per <paramref name="eventId"/>: a second call
    /// moves nothing and returns ALREADY_RECORDED.
    /// </summary>
    Task<Result<TransferResultDto>> TransferOnceAsync(
        Guid broadcasterId,
        TransferCommand command,
        Guid eventId,
        CancellationToken ct = default
    );

    /// <summary>Broadcaster/admin manual credit or debit (EntryType admin_adjust), recording actor + reason.</summary>
    Task<Result<CurrencyLedgerEntryDto>> AdminAdjustAsync(
        Guid broadcasterId,
        AdminAdjustCommand command,
        CancellationToken ct = default
    );

    /// <summary>Freezes/unfreezes a wallet (anti-abuse). No ledger effect.</summary>
    Task<Result<CurrencyAccountDto>> SetFrozenAsync(
        Guid broadcasterId,
        Guid viewerUserId,
        bool frozen,
        CancellationToken ct = default
    );

    /// <summary>Paginated ledger history for one viewer, newest first.</summary>
    Task<Result<PagedList<CurrencyLedgerEntryDto>>> GetLedgerAsync(
        Guid broadcasterId,
        Guid viewerUserId,
        PaginationParams pagination,
        CancellationToken ct = default
    );
}
