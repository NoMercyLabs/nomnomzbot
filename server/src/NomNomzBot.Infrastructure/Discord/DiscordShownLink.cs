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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Discord.Entities;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Discord;

/// <summary>
/// The Discord server a channel shows as connected. A linked Kick or YouTube channel shows the main channel's
/// server, because its Discord steps post there; only the main channel can disconnect that one.
/// </summary>
internal static class DiscordShownLink
{
    public const string OnMainChannelCode = "DISCORD_ON_MAIN_CHANNEL";

    /// <summary>The main channel's newest server, else the channel's own newest, else null.</summary>
    public static async Task<DiscordGuildConnection?> FindAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        List<Guid> channels = await ConfigOwner.OwnAndConfigAsync(db, broadcasterId, ct);
        return await db
            .DiscordGuildConnections.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(link => channels.Contains(link.BroadcasterId) && link.DeletedAt == null)
            .OrderBy(link => link.BroadcasterId == broadcasterId)
            .ThenByDescending(link => link.CreatedAt)
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>Refuses a disconnect from <paramref name="broadcasterId"/> when the shown server is the main channel's.</summary>
    public static Result EnsureLinkedHere(DiscordGuildConnection? shown, Guid broadcasterId) =>
        (shown is null || shown.BroadcasterId == broadcasterId) switch
        {
            true => Result.Success(),
            false => Result.Failure(
                "Discord is linked to your main channel. Open that channel to disconnect it.",
                OnMainChannelCode
            ),
        };
}
