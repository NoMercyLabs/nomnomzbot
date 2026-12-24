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

public static class TwitchChatterReading
{
    // Helix returns at most 1000 chatters per page.
    private const int PageSize = 1000;

    public static async Task<TwitchChatterList> ReadAllChattersAsync(
        this ITwitchChatAssetsApi chatAssets,
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        List<TwitchChatter> chatters = [];
        int total = 0;
        string? cursor = null;
        do
        {
            Result<TwitchPage<TwitchChatter>> page = await chatAssets.GetChattersAsync(
                broadcasterId,
                new(After: cursor, PageSize: PageSize),
                ct
            );
            if (page.IsFailure)
                return new(chatters, total, page);

            chatters.AddRange(page.Value.Items);
            total = page.Value.Total;
            cursor = page.Value.NextCursor;
        } while (cursor is not null);

        return new(chatters, total, Failure: null);
    }
}
