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
/// The event only says which wallet moved; all three totals are the signed sums of that wallet's ledger
/// (<see cref="CurrencyLedgerTotals"/>), so earned - spent == balance. Re-applying an event must change nothing
/// (the <see cref="IProjection.ApplyAsync"/> contract): an operator's windowed replay folds events the driver
/// already folded. So every fold is gated on <see cref="CurrencyAccount.LastAppliedStreamPosition"/> — an event at or below the
/// wallet's high-water mark is a no-op, and <see cref="ResetAsync"/> zeroes the mark so a rebuild folds all.
///
/// For live entries <c>CurrencyAccountService</c> writes only <c>Balance</c>, which its funds and cap checks need
/// at once; the lifetime totals are set here, so no credit is counted twice.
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
        if (accountId is null)
            return Result.Success();

        long position = @event.StreamPosition;

        // Totals come from the ledger, never from the event: a late event would set the balance back, and an
        // event the stream gate skips would lose its amount.
        await db
            .CurrencyAccounts.Where(a =>
                a.Id == accountId.Value
                && a.BroadcasterId == broadcasterId
                && a.LastAppliedStreamPosition < position
            )
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetLedgerTotals(db)
                        .SetProperty(a => a.LastAppliedStreamPosition, position)
                        .SetProperty(a => a.LastActivityAt, @event.OccurredAt),
                cancellationToken
            );

        return Result.Success();
    }

    public async Task<Result> ResetAsync(
        Guid? broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        // Not zero: points paid from history have no event, so a replay alone would lose them.
        IQueryable<CurrencyAccount> accounts = broadcasterId switch
        {
            { } id => db.CurrencyAccounts.Where(a => a.BroadcasterId == id),
            _ => db.CurrencyAccounts,
        };
        await accounts.ExecuteUpdateAsync(
            setters =>
                setters.SetLedgerTotals(db).SetProperty(a => a.LastAppliedStreamPosition, 0L),
            cancellationToken
        );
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
