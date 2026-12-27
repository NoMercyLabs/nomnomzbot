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
using NomNomzBot.Domain.Discord.Entities;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Discord;

/// <summary>
/// Finds the go-live post a second platform joins. A streamer who is live on two platforms at once gets one
/// post that names both, so the later platform adds a line to the first post instead of posting again.
/// </summary>
internal static class DiscordLivePosts
{
    /// <summary>Two platforms that start this close together are one stream, also before the first is stored as live.</summary>
    private static readonly TimeSpan SameStart = TimeSpan.FromMinutes(5);

    /// <summary>Two platforms often start in the same second; the later one waits until the first post is stored.</summary>
    private static readonly ConnectionRefreshGate Gate = new();

    public static Task<IDisposable> WaitForTurnAsync(Guid configId, CancellationToken ct) =>
        Gate.AcquireAsync(configId.ToString(), ct);

    /// <summary>One key per stream start on one platform.</summary>
    public static string DedupeKey(string provider, DateTimeOffset startedAt) =>
        $"{KeyPrefix(provider)}{startedAt.UtcDateTime:O}";

    /// <summary>
    /// The rule's last go-live post, when it belongs to the stream that runs now on another platform of the
    /// same streamer; otherwise null, and the go-live gets its own post.
    /// </summary>
    public static async Task<DiscordNotificationDispatch?> FindRunningAsync(
        IApplicationDbContext db,
        Guid configId,
        Guid liveChannelId,
        string provider,
        DateTime now,
        CancellationToken ct
    )
    {
        DiscordNotificationDispatch? last = await db
            .DiscordNotificationDispatches.Where(d =>
                d.NotificationConfigId == configId
                && d.Status == DiscordNotificationDispatcher.StatusSent
                && d.PostedMessageId != null
                && d.PostedContent != null
            )
            .OrderByDescending(d => d.DispatchedAt)
            .FirstOrDefaultAsync(ct);
        if (last is null)
            return null;

        bool otherPlatform = !last.DedupeKey.StartsWith(
            KeyPrefix(provider),
            StringComparison.Ordinal
        );
        if (otherPlatform && now - last.DispatchedAt <= SameStart)
            return last;

        List<Guid> channels = await ConfigOwner.ChannelsOnStreamAsync(db, liveChannelId, ct);
        List<Guid> liveElsewhere = await db
            .Channels.Where(c => channels.Contains(c.Id) && c.Id != liveChannelId && c.IsLive)
            .Select(c => c.Id)
            .ToListAsync(ct);
        if (liveElsewhere.Count == 0)
            return null;

        List<OpenStream> open = await db
            .Streams.Where(s => liveElsewhere.Contains(s.ChannelId) && s.EndedAt == null)
            .Select(s => new OpenStream(s.ChannelId, s.StartedAt))
            .ToListAsync(ct);

        // An older post belongs to an earlier stream. A missed offline can leave an old row open, so only the
        // newest start of each channel counts.
        bool postedDuringALiveStream = open.GroupBy(s => s.ChannelId)
            .Select(group => group.Max(s => s.StartedAt))
            .Any(start => start is { } at && last.DispatchedAt >= at.UtcDateTime);
        return postedDuringALiveStream ? last : null;
    }

    private static string KeyPrefix(string provider) => $"go_live:{provider}:";

    private sealed record OpenStream(Guid ChannelId, DateTimeOffset? StartedAt);
}
