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
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Music.Entities;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Music;

/// <summary>The song requests of one person: an erasure takes them out of every channel's queue, with a refund.</summary>
public sealed class PersonLiveSongs(IMusicService music, AppDbContext db) : IPersonLiveWork
{
    public string Table => "SongRequestQueueItems";

    public Task<int> CountAsync(Guid personId, CancellationToken cancellationToken) =>
        RowsOf(personId).CountAsync(cancellationToken);

    public async Task<int> StopAsync(Guid personId, CancellationToken cancellationToken)
    {
        int rows = await CountAsync(personId, cancellationToken);
        await music.RemoveAllFromPersonAsync(personId, cancellationToken);
        // Last: a row without a live song belongs to a queue that this instance does not hold.
        await RowsOf(personId).ExecuteDeleteAsync(cancellationToken);
        return rows;
    }

    private IQueryable<SongRequestQueueItem> RowsOf(Guid personId) =>
        db.SongRequestQueueItems.Where(row => row.RequesterUserId == personId);
}
