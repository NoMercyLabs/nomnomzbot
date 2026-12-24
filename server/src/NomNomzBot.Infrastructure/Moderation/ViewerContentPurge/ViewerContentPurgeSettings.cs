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
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;

/// <summary>
/// The streamer's choice for timeouts, the same in every linked chat. A ban always removes a viewer's content. A timeout does it only when the
/// channel set <see cref="PurgeOnTimeoutKey"/> to <c>true</c>; the default is off.
/// </summary>
public sealed class ViewerContentPurgeSettings(IApplicationDbContext db)
{
    public const string PurgeOnTimeoutKey = "moderation.purge_content_on_timeout";

    public async Task<bool> PurgeOnTimeoutAsync(Guid broadcasterId, CancellationToken ct = default)
    {
        Guid ownerChannelId = await ConfigOwner.ResolveAsync(db, broadcasterId, ct);
        string? value = await db
            .Configurations.Where(row =>
                row.BroadcasterId == ownerChannelId && row.Key == PurgeOnTimeoutKey
            )
            .Select(row => row.Value)
            .FirstOrDefaultAsync(ct);
        return string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
    }

    public async Task SetPurgeOnTimeoutAsync(
        Guid broadcasterId,
        bool enabled,
        CancellationToken ct = default
    )
    {
        string stored = enabled switch
        {
            true => "true",
            false => "false",
        };
        Configuration? row = await db.Configurations.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId && c.Key == PurgeOnTimeoutKey,
            ct
        );
        if (row is null)
            db.Configurations.Add(
                new()
                {
                    BroadcasterId = broadcasterId,
                    Key = PurgeOnTimeoutKey,
                    Value = stored,
                }
            );
        else
            row.Value = stored;

        await db.SaveChangesAsync(ct);
    }
}
