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

using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Music;

/// <summary>
/// Takes a waiting song out of the queue when its requester left Twitch chat and stayed away for the channel's
/// <see cref="MusicConfigDto.RemoveAfterAwayMinutes"/>. Runs after every complete chatter read. Only a viewer known
/// to have been in this Twitch chat recently can "leave": Kick, YouTube and request-page requesters are never in the
/// chatter list, so their songs stay. The song already handed to the player stays too.
/// </summary>
public sealed class AbsentRequesterSweep(
    IServiceScopeFactory scopeFactory,
    ISongRequestQueueStore store,
    ILogger<AbsentRequesterSweep> logger
)
{
    // A longer silence between two reads (stream ended, Twitch unreachable) proves nothing about who was away.
    private static readonly TimeSpan MaxReadGap = TimeSpan.FromMinutes(11);

    // A read that comes a moment early must not push the removal out to the next one.
    private static readonly TimeSpan TimerSlack = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan RecentlyInChat = TimeSpan.FromHours(12);

    private readonly ConcurrentDictionary<Guid, AwayClocks> _clocks = new();

    private sealed record AwayClocks(
        DateTime ReadAt,
        IReadOnlyDictionary<SongRequestEntry, DateTime> AwaySince
    );

    /// <summary>Removes the songs whose requester's time is up. Returns how many songs left the queue.</summary>
    public async Task<int> RunAsync(
        Guid broadcasterId,
        IReadOnlyCollection<TwitchChatter> chatters,
        DateTime now,
        CancellationToken ct = default
    )
    {
        using IServiceScope scope = scopeFactory.CreateScope();
        IMusicConfigService configs =
            scope.ServiceProvider.GetRequiredService<IMusicConfigService>();
        Result<MusicConfigDto> config = await configs.GetConfigAsync(broadcasterId.ToString(), ct);
        if (config.IsFailure || config.Value.RemoveAfterAwayMinutes <= 0)
        {
            _clocks.TryRemove(broadcasterId, out _);
            return 0;
        }

        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        IReadOnlyDictionary<SongRequestEntry, DateTime> awaySince = await AdvanceClocksAsync(
            db,
            broadcasterId,
            chatters,
            now,
            ct
        );
        _clocks[broadcasterId] = new(now, awaySince);

        TimeSpan limit = TimeSpan.FromMinutes(config.Value.RemoveAfterAwayMinutes) - TimerSlack;
        List<SongRequestEntry> expired =
        [
            .. awaySince.Where(pair => now - pair.Value >= limit).Select(pair => pair.Key),
        ];
        return (expired.Count == 0) switch
        {
            true => 0,
            false => await RemoveAsync(scope.ServiceProvider, broadcasterId, expired, ct),
        };
    }

    private async Task<IReadOnlyDictionary<SongRequestEntry, DateTime>> AdvanceClocksAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        IReadOnlyCollection<TwitchChatter> chatters,
        DateTime now,
        CancellationToken ct
    )
    {
        // Keyed by reference: two requests for the same song are two entries with their own clock.
        Dictionary<SongRequestEntry, DateTime> next = new(ReferenceEqualityComparer.Instance);
        HashSet<string> present = new(
            chatters.SelectMany(c => new[] { c.UserLogin, c.UserName }),
            StringComparer.OrdinalIgnoreCase
        );
        List<SongRequestEntry> absent =
        [
            .. WaitingEntries(broadcasterId).Where(entry => !present.Contains(entry.RequestedBy)),
        ];
        if (absent.Count == 0)
            return next;

        Dictionary<string, DateTime> lastSeen = await LastSeenInTwitchChatAsync(
            db,
            broadcasterId,
            [.. absent.Select(entry => entry.RequestedBy.ToLowerInvariant()).Distinct()],
            ct
        );
        AwayClocks? previous =
            _clocks.TryGetValue(broadcasterId, out AwayClocks? known)
            && now - known.ReadAt <= MaxReadGap
                ? known
                : null;

        foreach (SongRequestEntry entry in absent)
        {
            if (
                !lastSeen.TryGetValue(entry.RequestedBy, out DateTime seenAt)
                || now - seenAt > RecentlyInChat
            )
                continue;

            next[entry] =
                previous is not null
                && previous.AwaySince.TryGetValue(entry, out DateTime since)
                && seenAt <= since
                    ? since
                    : now;
        }

        return next;
    }

    private IEnumerable<SongRequestEntry> WaitingEntries(Guid broadcasterId)
    {
        string key = broadcasterId.ToString();
        SongRequestEntry? inFlight = store.GetInFlight(key);
        return (store.TryGet(key)?.GetSnapshot() ?? [])
            .Select(queued => queued.Item)
            .Where(entry => !ReferenceEquals(entry, inFlight) && CanLeaveTwitchChat(entry));
    }

    // Only a Twitch requester can be missing from the Twitch chatter list. An unknown platform (after a
    // restart) is judged by the name.
    private static bool CanLeaveTwitchChat(SongRequestEntry entry) =>
        entry.RequesterPlatform is null or AuthEnums.Platform.Twitch;

    /// <summary>
    /// When each named viewer was last seen, for names that belong to Twitch viewers only. A name that is also a
    /// viewer on another platform is left out, because the requester could be that viewer. The channel owner and
    /// viewers who opted out of analytics (their last-seen is never stamped) are left out too.
    /// </summary>
    private static async Task<Dictionary<string, DateTime>> LastSeenInTwitchChatAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        List<string> names,
        CancellationToken ct
    )
    {
        Guid ownerId = await db
            .Channels.Where(c => c.Id == broadcasterId)
            .Select(c => c.OwnerUserId)
            .FirstOrDefaultAsync(ct);
        var profiles = await db
            .ViewerProfiles.Where(p =>
                p.BroadcasterId == broadcasterId
                && (
                    names.Contains(p.UsernameSnapshot!.ToLower())
                    || names.Contains(p.DisplayNameSnapshot!.ToLower())
                )
            )
            .Select(p => new
            {
                p.UsernameSnapshot,
                p.DisplayNameSnapshot,
                p.LastSeenAt,
                CanLeave = p.ViewerUserId != ownerId
                    && !p.IsAnalyticsOptedOut
                    && db.Users.Any(u =>
                        u.Id == p.ViewerUserId && u.TwitchUserId == p.ViewerTwitchUserId
                    ),
            })
            .ToListAsync(ct);

        Dictionary<string, DateTime> result = new(StringComparer.OrdinalIgnoreCase);
        foreach (string name in names)
        {
            var matches = profiles
                .Where(p =>
                    string.Equals(p.UsernameSnapshot, name, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(
                        p.DisplayNameSnapshot,
                        name,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                .ToList();
            if (matches.All(p => p.CanLeave) && matches.Max(p => p.LastSeenAt) is { } seenAt)
                result[name] = seenAt;
        }

        return result;
    }

    private async Task<int> RemoveAsync(
        IServiceProvider services,
        Guid broadcasterId,
        List<SongRequestEntry> expired,
        CancellationToken ct
    )
    {
        IMusicService music = services.GetRequiredService<IMusicService>();
        MusicChat chat = services.GetRequiredService<MusicChat>();
        int total = 0;
        foreach (
            IGrouping<string, SongRequestEntry> songs in expired.GroupBy(
                entry => entry.RequestedBy,
                StringComparer.OrdinalIgnoreCase
            )
        )
        {
            int removed = 0;
            foreach (SongRequestEntry entry in songs)
            {
                if (await RemoveEntryAsync(music, broadcasterId, entry, ct))
                    removed++;
            }

            if (removed == 0)
                continue;

            total += removed;
            logger.LogInformation(
                "Removed {Count} queued song(s) of {Requester} in {BroadcasterId}: away from chat too long.",
                removed,
                songs.Key,
                broadcasterId
            );
            string what = removed == 1 ? "their song is" : $"their {removed} songs are";
            await chat.SendAsync(
                broadcasterId,
                $"{songs.Key} left the chat, so {what} out of the queue.",
                ct
            );
        }

        return total;
    }

    private async Task<bool> RemoveEntryAsync(
        IMusicService music,
        Guid broadcasterId,
        SongRequestEntry entry,
        CancellationToken ct
    )
    {
        // Read again per song: the queue moves while earlier songs are taken out.
        string key = broadcasterId.ToString();
        if (ReferenceEquals(store.GetInFlight(key), entry))
            return false;

        List<SongRequestEntry> queue =
        [
            .. (store.TryGet(key)?.GetSnapshot() ?? []).Select(queued => queued.Item),
        ];
        int position = queue.FindIndex(queued => ReferenceEquals(queued, entry));
        return position >= 0 && await music.RemoveFromQueueAsync(key, position, ct);
    }
}
