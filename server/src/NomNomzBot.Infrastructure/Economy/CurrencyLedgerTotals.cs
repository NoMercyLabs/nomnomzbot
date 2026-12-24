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
using Microsoft.EntityFrameworkCore.Query;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Economy.Entities;

namespace NomNomzBot.Infrastructure.Economy;

/// <summary>
/// Sets the three wallet totals from the wallet's own ledger, so balance == earned - spent. The ledger is the
/// source of truth: it also holds the entries that were written without an event.
/// </summary>
internal static class CurrencyLedgerTotals
{
    public static UpdateSettersBuilder<CurrencyAccount> SetLedgerTotals(
        this UpdateSettersBuilder<CurrencyAccount> setters,
        IApplicationDbContext db
    ) =>
        setters
            .SetProperty(
                a => a.Balance,
                a =>
                    db.CurrencyLedgerEntries.IgnoreQueryFilters()
                        .Where(e => e.AccountId == a.Id)
                        .Sum(e => e.Amount)
            )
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
            );
}
