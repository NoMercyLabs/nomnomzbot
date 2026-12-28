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
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Platform;

/// <summary>
/// PRODUCT-ALIGNMENT D1: config is shared across platforms. A YouTube or Kick presence row runs the
/// config of the same streamer's Twitch channel, where the dashboard edits it. Any other channel, or a
/// streamer with no Twitch channel, runs its own.
/// </summary>
public static class ConfigOwner
{
    /// <summary>
    /// The same answer from the registry's memory when the channel is loaded there, so a chat message costs
    /// no extra read. Only a channel that is not loaded is looked up in the database.
    /// </summary>
    public static async Task<Guid> ResolveAsync(
        IChannelRegistry? registry,
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken ct
    ) =>
        registry?.Get(broadcasterId)?.ConfigBroadcasterId
        ?? await ResolveAsync(db, broadcasterId, ct);

    public static async Task<Guid> ResolveAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        var row = await db
            .Channels.Where(c => c.Id == broadcasterId)
            .Select(c => new { c.Provider, c.OwnerUserId })
            .FirstOrDefaultAsync(ct);
        if (row is null or { Provider: AuthEnums.Platform.Twitch })
            return broadcasterId;

        Guid main = await db
            .Channels.Where(c =>
                c.OwnerUserId == row.OwnerUserId && c.Provider == AuthEnums.Platform.Twitch
            )
            .OrderBy(c => c.CreatedAt)
            .Select(c => c.Id)
            .FirstOrDefaultAsync(ct);
        return main == Guid.Empty ? broadcasterId : main;
    }

    /// <summary>The channels of <paramref name="channelIds"/> that run their own config, in the same order.</summary>
    public static async Task<List<Guid>> OnlyMainChannelsAsync(
        IApplicationDbContext db,
        IReadOnlyCollection<Guid> channelIds,
        CancellationToken ct
    )
    {
        if (channelIds.Count == 0)
            return [];

        List<Guid> linked = await db
            .Channels.Where(channel =>
                channelIds.Contains(channel.Id)
                && channel.Provider != AuthEnums.Platform.Twitch
                && db.Channels.Any(main =>
                    main.OwnerUserId == channel.OwnerUserId
                    && main.Provider == AuthEnums.Platform.Twitch
                )
            )
            .Select(channel => channel.Id)
            .ToListAsync(ct);
        return [.. channelIds.Where(channelId => !linked.Contains(channelId))];
    }

    /// <summary>
    /// The channel itself and the main channel whose config it runs: the only channels whose pipelines and
    /// commands may be bound to it. One id when they are the same channel.
    /// </summary>
    public static Task<List<Guid>> OwnAndConfigAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken ct
    ) => OwnAndConfigAsync(registry: null, db, broadcasterId, ct);

    /// <summary>The same answer from the registry's memory when the channel is loaded there.</summary>
    public static async Task<List<Guid>> OwnAndConfigAsync(
        IChannelRegistry? registry,
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        Guid configChannelId = await ResolveAsync(registry, db, broadcasterId, ct);
        return (configChannelId == broadcasterId) switch
        {
            true => [broadcasterId],
            false => [broadcasterId, configChannelId],
        };
    }

    /// <summary>The channel itself, plus every other channel of the streamer that runs its config.</summary>
    public static async Task<List<Guid>> ChannelsRunningAsync(
        IApplicationDbContext db,
        Guid configChannelId,
        CancellationToken ct
    )
    {
        List<Guid> others = await db
            .Channels.Where(channel =>
                channel.Id != configChannelId
                && channel.Provider != AuthEnums.Platform.Twitch
                && db.Channels.Any(config =>
                    config.Id == configChannelId && config.OwnerUserId == channel.OwnerUserId
                )
            )
            .Select(channel => channel.Id)
            .ToListAsync(ct);

        // All other channels of one streamer run the same config, so the first answers for the rest.
        if (others.Count == 0 || await ResolveAsync(db, others[0], ct) != configChannelId)
            return [configChannelId];
        return [configChannelId, .. others];
    }

    /// <summary>
    /// Every channel on the same stream as this one, so on the same overlays. The first is the config owner,
    /// whose overlays they are.
    /// </summary>
    public static async Task<List<Guid>> ChannelsOnStreamAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken ct
    ) => await ChannelsRunningAsync(db, await ResolveAsync(db, broadcasterId, ct), ct);
}
