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

using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat;
using NomNomzBot.Domain.Stream.Events;

namespace NomNomzBot.Infrastructure.Services.Analytics;

/// <summary>One stream's activity window: start to end (or "now" while the stream is live).</summary>
internal readonly record struct StreamWindow(string StreamId, DateTime Start, DateTime End);

/// <summary>A stream's chat lines and distinct chatters inside its window.</summary>
internal readonly record struct StreamChatCounts(long TotalMessages, int UniqueChatters);

/// <summary>
/// Window-folded chat and follow counts for many streams in ONE query per metric (a UNION of keyed window
/// slices, grouped by stream) instead of a query per stream. The single-stream view calls it with one window,
/// so the list and the detail count the same way.
/// </summary>
internal static class StreamActivityCounts
{
    public const string FollowEventType = "channel.follow";

    public static async Task<Dictionary<string, StreamChatCounts>> ChatByStreamAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        IReadOnlyList<StreamWindow> windows,
        CancellationToken ct
    )
    {
        IQueryable<StreamUser>? keyed = null;
        foreach (StreamWindow w in windows)
        {
            string streamId = w.StreamId;
            DateTime start = w.Start;
            DateTime end = w.End;
            IQueryable<StreamUser> slice = db
                .ChatMessages.WrittenByPeople()
                .Where(m =>
                    m.BroadcasterId == broadcasterId && m.CreatedAt >= start && m.CreatedAt < end
                )
                .Select(m => new StreamUser { StreamId = streamId, UserId = m.UserId });
            keyed = keyed is null ? slice : keyed.Concat(slice);
        }

        if (keyed is null)
            return [];

        return await keyed
            .GroupBy(r => r.StreamId)
            .Select(g => new
            {
                StreamId = g.Key,
                Total = g.LongCount(),
                Chatters = g.Select(r => r.UserId).Distinct().Count(),
            })
            .ToDictionaryAsync(g => g.StreamId, g => new StreamChatCounts(g.Total, g.Chatters), ct);
    }

    public static async Task<Dictionary<string, int>> FollowsByStreamAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        IReadOnlyList<StreamWindow> windows,
        CancellationToken ct
    )
    {
        IQueryable<StreamUser>? keyed = null;
        foreach (StreamWindow w in windows)
        {
            string streamId = w.StreamId;
            DateTime start = w.Start;
            DateTime end = w.End;
            IQueryable<StreamUser> slice = db
                .ChannelEvents.Where(e =>
                    e.ChannelId == broadcasterId
                    && e.Type == FollowEventType
                    && e.CreatedAt >= start
                    && e.CreatedAt < end
                )
                .Select(e => new StreamUser { StreamId = streamId, UserId = e.Type });
            keyed = keyed is null ? slice : keyed.Concat(slice);
        }

        if (keyed is null)
            return [];

        return await keyed
            .GroupBy(r => r.StreamId)
            .Select(g => new { StreamId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.StreamId, g => g.Count, ct);
    }

    /// <summary>
    /// The categories each stream switched to while it ran, newest switch first. The stream row keeps only the
    /// category it started with, so the later ones come from the journaled channel updates.
    /// </summary>
    public static async Task<Dictionary<string, List<string>>> CategorySwitchesByStreamAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        IReadOnlyList<StreamWindow> windows,
        CancellationToken ct
    )
    {
        if (windows.Count == 0)
            return [];

        DateTime from = windows.Min(w => w.Start);
        var updates = await db
            .EventJournals.AsNoTracking()
            .Where(j =>
                j.BroadcasterId == broadcasterId
                && j.EventType == nameof(ChannelUpdatedEvent)
                && !j.PayloadIsEncrypted
                && j.OccurredAt >= from
            )
            .OrderByDescending(j => j.OccurredAt)
            .Select(j => new { j.OccurredAt, j.Payload })
            .ToListAsync(ct);

        List<(DateTime At, string Category)> switches = [];
        foreach (var update in updates)
        {
            string? category = JsonNode
                .Parse(update.Payload)
                ?[nameof(ChannelUpdatedEvent.NewGameName)]?.GetValue<string>();
            if (!string.IsNullOrWhiteSpace(category))
                switches.Add((update.OccurredAt, category));
        }

        return windows.ToDictionary(
            w => w.StreamId,
            w =>
                switches
                    .Where(s => s.At >= w.Start && s.At < w.End)
                    .Select(s => s.Category)
                    .ToList()
        );
    }

    private sealed class StreamUser
    {
        public string StreamId { get; init; } = null!;
        public string UserId { get; init; } = null!;
    }
}
