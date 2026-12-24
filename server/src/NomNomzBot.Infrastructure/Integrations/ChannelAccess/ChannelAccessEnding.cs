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
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Integrations.Dtos;

namespace NomNomzBot.Infrastructure.Integrations.ChannelAccess;

/// <summary>
/// One run of the channel kill switch: ends each link on its own, so one that fails is named and the next one
/// still runs, and keeps what the streamer is told afterwards.
/// </summary>
public sealed class ChannelAccessEnding(IApplicationDbContext db, ILogger logger)
{
    private readonly HashSet<string> _endedAtService = [];
    private readonly HashSet<string> _refusedByService = [];
    private readonly HashSet<string> _removeByHand = [];
    private readonly HashSet<string> _notEnded = [];
    private readonly HashSet<string> _disconnected = [];

    public int ConnectionsRevoked { get; set; }

    public void EndedAtService(string name) => _endedAtService.Add(name);

    public void RefusedByService(string name) => _refusedByService.Add(name);

    public void RemoveByHand(string name) => _removeByHand.Add(name);

    /// <summary>This was really on and is off now, unlike a part that had nothing to end.</summary>
    public void Disconnected(string name) => _disconnected.Add(name);

    /// <summary>Ends one link; a failure or an exception puts <paramref name="part"/> on the "not ended" list.</summary>
    public async Task<bool> EndAsync(string part, Func<Task<Result>> end)
    {
        try
        {
            Result ended = await end();
            if (ended.IsSuccess)
                return true;
            logger.LogWarning("Could not end {Part}: {Why}", part, ended.ErrorMessage);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not end {Part}", part);
        }

        _notEnded.Add(part);
        // What the failed link left unsaved must not fail the save of the next one too.
        if (db is DbContext context)
            context.ChangeTracker.Clear();
        return false;
    }

    /// <summary>Ends every link of a paged list that is still on, each on its own.</summary>
    public async Task EndEachAsync<TLink>(
        string part,
        Func<PaginationParams, Task<Result<PagedList<TLink>>>> list,
        Func<TLink, bool> isOn,
        Func<TLink, Task<Result>> end
    )
    {
        // The whole list is read first: a change during the read could move a link to a page already read.
        List<TLink> links = [];
        await EndAsync(
            part,
            async () =>
            {
                bool hasNextPage = true;
                for (int page = 1; hasNextPage; page++)
                {
                    PaginationParams asked = new(page, PaginationParams.MaxPageSize);
                    Result<PagedList<TLink>> listed = await list(asked);
                    if (listed.IsFailure)
                        return listed;
                    links.AddRange(listed.Value.Items);
                    hasNextPage = listed.Value.HasNextPage;
                }
                return Result.Success();
            }
        );
        foreach (TLink link in links.Where(isOn))
        {
            if (await EndAsync(part, () => end(link)))
                Disconnected(part);
        }
    }

    /// <summary>A service with one refused or still open link never counts as ended at the service.</summary>
    public ChannelTokenRevocationDto ToDto() =>
        new(ConnectionsRevoked, [.. _refusedByService])
        {
            EndedAtService = [.. _endedAtService.Except(_refusedByService).Except(_notEnded)],
            RemoveByHand = [.. _removeByHand],
            NotEnded = [.. _notEnded],
            Disconnected = [.. _disconnected],
        };
}
