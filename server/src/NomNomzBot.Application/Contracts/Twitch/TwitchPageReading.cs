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

using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Application.Contracts.Twitch;

public static class TwitchPageReading
{
    /// <summary>
    /// Reads a cursor-paged Twitch list to its end. A failed page fails the whole read, so a caller never takes
    /// a part of the list for all of it.
    /// </summary>
    public static async Task<Result<List<TItem>>> ReadAllAsync<TItem>(
        Func<TwitchPageRequest, CancellationToken, Task<Result<TwitchPage<TItem>>>> readPage,
        CancellationToken ct = default
    )
    {
        List<TItem> items = [];
        string? cursor = null;
        while (true)
        {
            Result<TwitchPage<TItem>> page = await readPage(new(After: cursor), ct);
            if (page.IsFailure)
                return page.WithValue<List<TItem>>([]);

            items.AddRange(page.Value.Items);
            string? next = page.Value.NextCursor;
            // An empty page, or the same cursor again, is the end too: asking on would never stop.
            if (string.IsNullOrEmpty(next) || next == cursor || page.Value.Items.Count == 0)
                return Result.Success(items);

            cursor = next;
        }
    }
}
