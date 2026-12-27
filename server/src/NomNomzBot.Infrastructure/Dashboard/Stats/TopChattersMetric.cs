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
using NomNomzBot.Application.Chat;
using NomNomzBot.Application.Dashboard.Dtos;
using NomNomzBot.Application.Dashboard.Stats;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Dashboard.Stats;

public sealed class TopChattersMetric(IApplicationDbContext db, StreamBanFilter bans)
    : StreamMetric<List<StreamStatsNamedCountDto>>
{
    public override string Key => "topChatters";

    protected override async Task<List<StreamStatsNamedCountDto>> ComputeAsync(
        StreamWindow window,
        CancellationToken ct
    )
    {
        BannedPeople banned = await bans.ForStreamAsync(window, ct);
        var rows = await db
            .ChatMessages.AsNoTracking()
            .WrittenByPeople()
            .InWindow(window)
            .WithoutBanned(banned)
            .Select(m => new
            {
                m.Provider,
                m.UserId,
                m.DisplayName,
            })
            .ToListAsync(ct);
        HiddenPeople hidden = await db.HiddenFromBoardsAsync(window.ChannelIds, ct);
        StreamPeople people = await StreamPeople.ReadAsync(
            db,
            rows.Select(row => (row.Provider, row.UserId)),
            ct
        );
        return StreamRanking.Top(
            rows.Where(row => !hidden.HasAccount(row.Provider, row.UserId))
                .GroupBy(row => people.KeyOf(row.Provider, row.UserId))
                .Select(person => (person.First().DisplayName, person.Count()))
        );
    }

    protected override void Assign(StreamStatsDto stats, List<StreamStatsNamedCountDto> result) =>
        stats.TopChatters = result;
}
