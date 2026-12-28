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

using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The one writer that keeps every <see cref="PlatformConnection"/> in step with its <see cref="Channel"/> row.
/// <c>PlatformConnectionInterceptor</c> calls it for each save that touches such a column, so no caller can
/// forget it. The connection of a linked channel hangs under the main channel (<see cref="OwnedChannels.MainFirst"/>)
/// and keeps the old id. A deleted channel, and a second channel on one platform, keep their own connection.
/// </summary>
internal static class ChannelConnectionWriter
{
    /// <summary>The columns both tables have; the connection copies them from the channel.</summary>
    public static readonly IReadOnlyList<string> CopiedColumns =
    [
        nameof(Channel.Provider),
        nameof(Channel.ExternalChannelId),
        nameof(Channel.IsLive),
        nameof(Channel.Title),
        nameof(Channel.GameId),
        nameof(Channel.GameName),
        nameof(Channel.Language),
        nameof(Channel.StreamDelay),
        nameof(Channel.Tags),
        nameof(Channel.ContentLabels),
        nameof(Channel.IsBrandedContent),
        nameof(Channel.BotJoinedAt),
        nameof(Channel.BotIsModerator),
        nameof(Channel.BotModeratorStatusBotUserId),
        nameof(Channel.BotModeratorStatusChangedAt),
        nameof(Channel.BotModeratorRemovedAt),
        nameof(Channel.BotChoice),
        nameof(Channel.RewardsSyncedAt),
        nameof(Channel.DeletedAt),
    ];

    private static readonly IReadOnlyList<(PropertyInfo From, PropertyInfo To)> Copies =
    [
        .. CopiedColumns.Select(name =>
            (typeof(Channel).GetProperty(name)!, typeof(PlatformConnection).GetProperty(name)!)
        ),
    ];

    /// <summary>The connection that belongs to this <c>Channels</c> row, main or linked.</summary>
    public static IQueryable<PlatformConnection> OfChannelRow(
        this IQueryable<PlatformConnection> connections,
        Guid channelId
    ) =>
        connections.Where(connection =>
            (connection.FormerChannelId ?? connection.ChannelId) == channelId
        );

    /// <summary>
    /// Brings the connections of these streamers in step with their channels as the coming save leaves them.
    /// It also repairs what the previous version wrote. Nothing is saved here.
    /// </summary>
    public static async Task SyncAsync(
        DbContext db,
        IReadOnlyCollection<Guid> ownerUserIds,
        DateTime now,
        CancellationToken ct
    )
    {
        // The connections first: a channel that changes in between then gives its newer value.
        await LoadConnectionsAsync(db, ownerUserIds, ct);
        List<Channel> channels = await ChannelsAfterSaveAsync(db, ownerUserIds, now, ct);
        List<PlatformConnection> known = [.. db.Set<PlatformConnection>().Local];

        PlatformConnection Claim(Channel channel)
        {
            if (ClaimKnown(known, channel, channels, now) is { } found)
                return found;
            PlatformConnection added = new() { DisplayName = channel.Name };
            db.Set<PlatformConnection>().Add(added);
            return added;
        }

        foreach (IGrouping<Guid, Channel> owned in channels.GroupBy(row => row.OwnerUserId))
        {
            List<Channel> live =
            [
                .. owned.Where(channel => channel.DeletedAt is null).AsQueryable().MainFirst(),
            ];
            HashSet<string> platforms = [];
            foreach (Channel channel in live)
            {
                bool isLinked = platforms.Add(channel.Provider) && channel != live[0];
                Copy(channel, isLinked ? live[0].Id : channel.Id, Claim(channel));
            }
            foreach (Channel channel in owned.Where(channel => channel.DeletedAt is not null))
                Copy(channel, channel.Id, Claim(channel));
        }
    }

    /// <summary>
    /// Sets the full name the platform shows for this channel; <see cref="Channel.Name"/> can be shorter.
    /// The channel gets its connection here when it has none. Nothing is saved here.
    /// </summary>
    public static async Task SetDisplayNameAsync(
        IApplicationDbContext db,
        Channel channel,
        string displayName,
        DateTime now,
        CancellationToken ct
    )
    {
        await SyncAsync((DbContext)db, [channel.OwnerUserId], now, ct);
        db
            .PlatformConnections.Local.Where(connection => IsFor(connection, channel))
            .OrderBy(connection => connection.DeletedAt is not null)
            .First()
            .DisplayName = displayName;
    }

    private static Task LoadConnectionsAsync(
        DbContext db,
        IReadOnlyCollection<Guid> ownerUserIds,
        CancellationToken ct
    ) =>
        db.Set<PlatformConnection>()
            .IgnoreQueryFilters()
            .Where(connection =>
                db.Set<Channel>()
                    .Any(channel =>
                        ownerUserIds.Contains(channel.OwnerUserId)
                        && (
                            channel.Id == connection.ChannelId
                            || channel.Id == connection.FormerChannelId
                            || (
                                channel.Provider == connection.Provider
                                && channel.ExternalChannelId == connection.ExternalChannelId
                            )
                        )
                    )
            )
            .LoadAsync(ct);

    /// <summary>The channel's one connection, or null. Any further one it has is retired.</summary>
    private static PlatformConnection? ClaimKnown(
        List<PlatformConnection> known,
        Channel channel,
        List<Channel> channels,
        DateTime now
    )
    {
        List<PlatformConnection> own =
        [
            .. known
                .Where(connection =>
                    IsFor(connection, channel)
                    || (
                        (connection.FormerChannelId ?? connection.ChannelId) == channel.Id
                        && !channels.Any(other => IsFor(connection, other))
                    )
                )
                .OrderByDescending(connection => IsFor(connection, channel))
                .ThenBy(connection => connection.DeletedAt is not null),
        ];
        foreach (PlatformConnection extra in own.Skip(1))
            extra.DeletedAt ??= now;
        return own.FirstOrDefault();
    }

    private static void Copy(Channel channel, Guid channelId, PlatformConnection connection)
    {
        foreach ((PropertyInfo from, PropertyInfo to) in Copies)
            to.SetValue(connection, from.GetValue(channel));

        bool isLinked = channelId != channel.Id;
        connection.ChannelId = channelId;
        connection.FormerChannelId = isLinked ? channel.Id : null;
        connection.IsPrimary = !isLinked;
        connection.Login = channel.Name;
        connection.State = channel.IsOnboarded switch
        {
            true => AuthEnums.PlatformConnectionState.Connected,
            false => AuthEnums.PlatformConnectionState.OpenedByModerator,
        };
        if (channel.IsOnboarded)
            connection.ConnectedAt ??= channel.BotJoinedAt ?? channel.CreatedAt;
    }

    private static bool IsFor(PlatformConnection connection, Channel channel) =>
        connection.Provider == channel.Provider
        && connection.ExternalChannelId == channel.ExternalChannelId;

    // A tracked channel can hold old values in the columns it does not save, so only what it saves counts.
    private static async Task<List<Channel>> ChannelsAfterSaveAsync(
        DbContext db,
        IReadOnlyCollection<Guid> ownerUserIds,
        DateTime now,
        CancellationToken ct
    )
    {
        Dictionary<Guid, Channel> channels = await db.Set<Channel>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(channel => ownerUserIds.Contains(channel.OwnerUserId))
            .ToDictionaryAsync(channel => channel.Id, ct);
        foreach (EntityEntry<Channel> entry in db.ChangeTracker.Entries<Channel>())
        {
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity.CreatedAt == default)
                    entry.Entity.CreatedAt = now;
                channels[entry.Entity.Id] = entry.Entity;
            }
            else if (channels.TryGetValue(entry.Entity.Id, out Channel? stored))
            {
                foreach (PropertyEntry saved in entry.Properties.Where(column => column.IsModified))
                    saved.Metadata.PropertyInfo?.SetValue(stored, saved.CurrentValue);
                if (entry.State == EntityState.Deleted)
                    stored.DeletedAt ??= now;
            }
        }
        return [.. channels.Values.Where(channel => ownerUserIds.Contains(channel.OwnerUserId))];
    }
}
