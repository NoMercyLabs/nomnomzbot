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
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The rows of the channel event log that name one person, by their user row or by the id of one of their platform
/// accounts inside <see cref="ChannelEvent.Data"/>.
/// </summary>
internal sealed class ChannelEventPerson(Guid userId, IReadOnlyList<PersonAccount> accounts)
{
    public async Task<List<ChannelEvent>> FindRowsAsync(
        IApplicationDbContext db,
        CancellationToken cancellationToken
    )
    {
        List<ChannelEvent> rows = await db
            .ChannelEvents.IgnoreQueryFilters()
            .Where(row => row.UserId == userId)
            .ToListAsync(cancellationToken);
        foreach (string id in accounts.Select(account => account.Id).Distinct())
        {
            // The quotes keep id 12 out of 123. The cast makes Postgres jsonb searchable as text.
            string quoted = $"%\"{id}\"%";
            rows.AddRange(
                await db
                    .ChannelEvents.FromSqlInterpolated(
                        $"SELECT * FROM \"ChannelEvents\" WHERE CAST(\"Data\" AS TEXT) LIKE {quoted}"
                    )
                    .IgnoreQueryFilters()
                    .ToListAsync(cancellationToken)
            );
        }

        return [.. rows.DistinctBy(row => row.Id).Where(IsIn)];
    }

    /// <summary>
    /// Takes the person out of every row that names them and returns how many rows that were. The rows stay, because
    /// the stream's counts read them; only a shoutout that still waits for the person goes. The caller saves.
    /// </summary>
    public async Task<int> EraseAsync(IApplicationDbContext db, CancellationToken cancellationToken)
    {
        List<ChannelEvent> rows = await FindRowsAsync(db, cancellationToken);
        db.ChannelEvents.RemoveRange(rows.Where(IsWaitingShoutout));
        foreach (ChannelEvent row in rows.Where(row => !IsWaitingShoutout(row)))
            Erase(row);

        return rows.Count;
    }

    /// <summary>What the row says about the person, for their own export.</summary>
    public string? OwnFacts(ChannelEvent row)
    {
        ChannelEventPersonData data = ChannelEventPersonData.Parse(row.Data);
        return data.OwnFacts(IdsFor(row, data));
    }

    private void Erase(ChannelEvent row)
    {
        ChannelEventPersonData data = ChannelEventPersonData.Parse(row.Data);
        data.Erase(IdsFor(row, data));
        row.Data = data.ToJson();
        if (row.UserId == userId)
            row.UserId = null;
    }

    private bool IsIn(ChannelEvent row)
    {
        if (row.UserId == userId)
            return true;

        ChannelEventPersonData data = ChannelEventPersonData.Parse(row.Data);
        return IdsFor(row, data)
            .Any(id => IsWaitingShoutout(row) ? data.HoldsValue(id) : data.NamesPerson(id));
    }

    /// <summary>The ids that mean this person on the row's own platform, at the row's own moment.</summary>
    private HashSet<string> IdsFor(ChannelEvent row, ChannelEventPersonData data)
    {
        string provider = data.Provider ?? DefaultProvider(row.Type);
        DateTime moment = data.OccurredAt ?? row.CreatedAt;
        return
        [
            .. accounts
                .Where(account =>
                    account.Provider.Equals(provider, StringComparison.OrdinalIgnoreCase)
                    && (account.Until is null || moment <= account.Until)
                )
                .Select(account => account.Id),
        ];
    }

    private static string DefaultProvider(string type) =>
        type.EndsWith(".youtube", StringComparison.Ordinal) switch
        {
            true => AuthEnums.Platform.YouTube,
            false => AuthEnums.Platform.Twitch,
        };

    private static bool IsWaitingShoutout(ChannelEvent row) =>
        row.Type.StartsWith("bot.shoutout.", StringComparison.Ordinal)
        && row.Type.Contains("pending", StringComparison.Ordinal);
}
