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

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The people one channel's boards leave out, as local user ids and as platform accounts, so each board can ask
/// in the key its own rows use.
/// </summary>
public sealed record HiddenPeople(
    HashSet<Guid> UserIds,
    HashSet<(string Platform, string Id)> Accounts
)
{
    public bool HasAccount(string platform, string? id) =>
        id is not null && Accounts.Contains((platform, id));
}
