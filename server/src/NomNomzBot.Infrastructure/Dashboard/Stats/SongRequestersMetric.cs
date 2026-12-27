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

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Dashboard.Dtos;
using NomNomzBot.Application.Dashboard.Stats;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Dashboard.Stats;

public sealed class SongRequestersMetric(IApplicationDbContext db, StreamBanFilter bans)
    : StreamMetric<StreamStatsRankedDto>
{
    private static readonly JsonSerializerOptions CamelCase = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public override string Key => "songRequesters";

    protected override async Task<StreamStatsRankedDto> ComputeAsync(
        StreamWindow window,
        CancellationToken ct
    )
    {
        DateTime from = window.From;
        DateTime to = window.To;
        IReadOnlyList<Guid> channelIds = window.ChannelIds;
        BannedPeople banned = await bans.ForStreamAsync(window, ct);
        var rows = await db
            .Records.IgnoreQueryFilters()
            .AsNoTracking()
            .WithoutBanned(banned)
            .Where(r =>
                channelIds.Contains(r.BroadcasterId)
                && r.RecordType == SongRequestHistory.RecordType
                && r.DeletedAt == null
                && r.CreatedAt >= from
                && r.CreatedAt <= to
            )
            .Select(r => new
            {
                r.Provider,
                r.UserId,
                r.Data,
            })
            .ToListAsync(ct);

        List<(string Platform, string Id)> requesters =
        [
            .. rows.Where(r => IsSong(r.Data)).Select(r => (r.Provider, r.UserId)),
        ];
        StreamPeople people = await StreamPeople.ReadAsync(db, requesters, ct);
        HiddenPeople hidden = await db.HiddenFromBoardsAsync(window.ChannelIds, ct);

        return new()
        {
            Total = requesters.Count,
            Top = StreamRanking.Top(
                requesters
                    .Where(account => !hidden.HasAccount(account.Platform, account.Id))
                    .GroupBy(account => people.KeyOf(account.Platform, account.Id))
                    .Select(person =>
                        (people.NameOf(person.First().Platform, person.First().Id), person.Count())
                    )
            ),
        };
    }

    private static bool IsSong(string data)
    {
        try
        {
            return JsonSerializer.Deserialize<SongRequestHistory>(data, CamelCase) is not null;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    protected override void Assign(StreamStatsDto stats, StreamStatsRankedDto result) =>
        stats.SongRequesters = result;
}
