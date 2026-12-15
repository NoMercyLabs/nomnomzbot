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

namespace NomNomzBot.Infrastructure.Music;

/// <summary>
/// Reads a channel's song title blocklist from the per-channel Configuration store: the key holds a JSON
/// array of words and tags. No saved value, or a value that is not a string array, means no filtering.
/// </summary>
internal static class SongTitleBlocklistSetting
{
    public const string Key = "music.request.titleBlocklist";

    public static async Task<IReadOnlyList<string>> ReadAsync(
        IApplicationDbContext db,
        Guid tenantId,
        CancellationToken cancellationToken
    )
    {
        string? saved = await db
            .Configurations.Where(c => c.BroadcasterId == tenantId && c.Key == Key)
            .Select(c => c.Value)
            .FirstOrDefaultAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(saved))
            return [];

        try
        {
            return JsonSerializer.Deserialize<List<string>>(saved) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
