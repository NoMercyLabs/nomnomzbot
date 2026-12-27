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
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>The one answer to "who speaks in this chat", for every send, read and moderator grant.</summary>
internal static class ChannelVoices
{
    /// <summary>
    /// A value of <see cref="AuthEnums.BotChoice"/>, or null while the streamer did not choose: then nobody
    /// speaks. A connected own bot always speaks, and "own" without one counts as not chosen.
    /// </summary>
    public static async Task<string?> ReadAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        if (await ChannelOwnBots.Of(db, broadcasterId).AnyAsync(ct))
            return AuthEnums.BotChoice.Own;

        string? stored = await StoredChoiceAsync(db, broadcasterId, ct);
        return stored == AuthEnums.BotChoice.Own ? null : stored;
    }

    /// <summary>
    /// The same answer for a Kick chat, where the own bot is the connected Kick bot. A Kick channel without a
    /// choice of its own follows the streamer's main channel.
    /// </summary>
    public static async Task<string?> ReadOnKickAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        if (await KickConnections.OwnBotAsync(db, broadcasterId, ct) is not null)
            return AuthEnums.BotChoice.Own;

        Guid mainChannelId = await ConfigOwner.ResolveAsync(db, broadcasterId, ct);
        string? stored =
            await StoredChoiceAsync(db, broadcasterId, ct)
            ?? await StoredChoiceAsync(db, mainChannelId, ct);
        return stored == AuthEnums.BotChoice.Own ? null : stored;
    }

    private static Task<string?> StoredChoiceAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken ct
    ) =>
        db
            .Channels.IgnoreQueryFilters()
            .Where(channel => channel.Id == broadcasterId)
            .Select(channel => channel.BotChoice)
            .FirstOrDefaultAsync(ct);

    /// <summary>Whether the streamer picked the shared bot and it still speaks here.</summary>
    public static async Task<bool> IsSharedBotAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken ct
    ) => await ReadAsync(db, broadcasterId, ct) == AuthEnums.BotChoice.Shared;
}
