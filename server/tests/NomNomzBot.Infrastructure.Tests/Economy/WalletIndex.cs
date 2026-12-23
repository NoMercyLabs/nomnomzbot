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
using NomNomzBot.Infrastructure.Tests.EventStore;

namespace NomNomzBot.Infrastructure.Tests.Economy;

/// <summary>The shared test model does not map the wallet index; this adds the one the migrations create.</summary>
internal static class WalletIndex
{
    public static Task CreateWalletIndexAsync(this EventStoreTestDbContext db) =>
        db.Database.ExecuteSqlRawAsync(
            "CREATE UNIQUE INDEX IX_CurrencyAccounts_BroadcasterId_ViewerUserId "
                + "ON CurrencyAccounts (BroadcasterId, ViewerUserId) WHERE DeletedAt IS NULL;"
        );
}
