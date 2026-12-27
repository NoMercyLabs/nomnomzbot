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
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Dashboard.Stats;

/// <summary>
/// Who is behind the platform accounts of one stream. Linked accounts are one person; accounts without a link
/// stay apart, also when two platforms use the same id or the same name.
/// </summary>
public sealed class StreamPeople
{
    private readonly Dictionary<(string Platform, string Id), User> _holders;

    private StreamPeople(Dictionary<(string Platform, string Id), User> holders) =>
        _holders = holders;

    public static async Task<StreamPeople> ReadAsync(
        IApplicationDbContext db,
        IEnumerable<(string Platform, string Id)> accounts,
        CancellationToken ct
    ) => new(await db.HoldersOfAccountsAsync(db.Users.AsNoTracking(), accounts, ct));

    /// <summary>The same key for every account of one person.</summary>
    public string KeyOf(string platform, string id) =>
        _holders.GetValueOrDefault((platform, id))?.Id.ToString() ?? $"{platform}:{id}";

    /// <summary>The person a fact is about; a fact without an account is known by its name only.</summary>
    public string KeyOf(StreamFact fact, string nameField)
    {
        string name = fact.NameOf(nameField);
        if (name == StreamFact.Anonymous || fact.PersonId() is not { Length: > 0 } id)
            return name;

        return KeyOf(fact.Platform(), id);
    }

    public string NameOf(string platform, string id) =>
        _holders.GetValueOrDefault((platform, id))?.DisplayName ?? id;
}
