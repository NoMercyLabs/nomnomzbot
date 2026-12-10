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
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Domain.Economy.Entities;

namespace NomNomzBot.Infrastructure.Economy;

/// <summary>
/// Folds <c>CurrencyCreditedEvent</c> and <c>CurrencyDebitedEvent</c> into <see cref="CurrencyAccount.Balance"/>,
/// <see cref="CurrencyAccount.LifetimeEarned"/>, and <see cref="CurrencyAccount.LifetimeSpent"/>.
///
/// The <c>BalanceAfter</c> value on the event is the authoritative running total from the service layer, so
/// the projection trusts it directly rather than computing deltas; the lifetime totals are the signed sums of
/// the wallet's ledger (earned = credits, spent = minus debits), so earned - spent == balance. Re-applying an event must change nothing
/// (the <see cref="IProjection.ApplyAsync"/> contract): an operator's windowed replay folds events the driver
/// already folded. So every fold is gated on <see cref="CurrencyAccount.LastAppliedStreamPosition"/> — an event at or below the
/// wallet's high-water mark is a no-op, and <see cref="ResetAsync"/> zeroes the mark so a rebuild folds all.
///
/// <c>LifetimeEarned</c>/<c>LifetimeSpent</c> are OWNED by this projection, not by
/// <c>CurrencyAccountService.AppendAsync</c> — S004j found AppendAsync also incrementing these same two
/// columns synchronously inside its own transaction, which double-counted every credit/debit the moment the
/// background <c>ProjectionRunner</c> folded the same event a second time. AppendAsync now only writes
/// <c>Balance</c> (which its insufficient-funds/max-balance CAS check needs synchronously) and
/// <c>LastActivityAt</c>; the lifetime totals accrue solely here, atomically via <c>ExecuteUpdateAsync</c>
/// column-plus-delta (never a tracked read-modify-write), so both the live incremental drive and a full
/// reset+replay land on the same numbers.
/// </summary>
public sealed class CurrencyBalanceProjection(IApplicationDbContext db) : IProjection
{
    private static readonly HashSet<string> Subscribed = new(StringComparer.Ordinal)
    {
        "CurrencyCreditedEvent",
        "CurrencyDebitedEvent",
    };

    public string Name => "currency-balance";
    public bool IsGlobal => false;
    public IReadOnlySet<string> SubscribedEventTypes => Subscribed;

    public async Task<Result> ApplyAsync(
        EventRecord @event,
        CancellationToken cancellationToken = default
    )
    {
        if (@event.BroadcasterId is not { } broadcasterId)
            return Result.Success();

        JObject? payload = TryParse(@event.PayloadJson);
        if (payload is null)
            return Result.Success();

        Guid? accountId =
            payload["AccountId"]?.Value<string>() is { } s && Guid.TryParse(s, out Guid aid)
                ? aid
                : null;
        long? balanceAfter = payload["BalanceAfter"]?.Value<long?>();
        long? amount = payload["Amount"]?.Value<long?>();

        if (accountId is null || balanceAfter is null || amount is null)
            return Result.Success();

        long position = @event.StreamPosition;

        // The lifetime totals are read from the wallet's own ledger, never accumulated from event deltas:
        // a debit event carries a NEGATIVE amount, and an event the stream gate skips would lose its delta.
        // The ledger is the source of truth, so the sums are the same whatever order events are folded in,
        // and re-applying an event changes nothing.
        await db
            .CurrencyAccounts.Where(a =>
                a.Id == accountId.Value
                && a.BroadcasterId == broadcasterId
                && a.LastAppliedStreamPosition < position
            )
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(a => a.Balance, balanceAfter.Value)
                        .SetProperty(a => a.LastAppliedStreamPosition, position)
                        .SetProperty(a => a.LastActivityAt, @event.OccurredAt)
                        .SetProperty(
                            a => a.LifetimeEarned,
                            a =>
                                db.CurrencyLedgerEntries.IgnoreQueryFilters()
                                    .Where(e => e.AccountId == a.Id && e.Amount > 0)
                                    .Sum(e => e.Amount)
                        )
                        .SetProperty(
                            a => a.LifetimeSpent,
                            a =>
                                -db
                                    .CurrencyLedgerEntries.IgnoreQueryFilters()
                                    .Where(e => e.AccountId == a.Id && e.Amount < 0)
                                    .Sum(e => e.Amount)
                        ),
                cancellationToken
            );

        return Result.Success();
    }

    public async Task<Result> ResetAsync(
        Guid? broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        // Balance is NOT purely replay-safe — resetting it would leave accounts at 0 until replay completes.
        // We zero the columns here so replay can rebuild from the full event history.
        List<CurrencyAccount> accounts = await (
            broadcasterId switch
            {
                { } id => db.CurrencyAccounts.Where(a => a.BroadcasterId == id),
                _ => db.CurrencyAccounts,
            }
        ).ToListAsync(cancellationToken);

        foreach (CurrencyAccount account in accounts)
        {
            account.Balance = 0;
            account.LifetimeEarned = 0;
            account.LifetimeSpent = 0;
            account.LastAppliedStreamPosition = 0;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private static JObject? TryParse(string json)
    {
        try
        {
            return JObject.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
