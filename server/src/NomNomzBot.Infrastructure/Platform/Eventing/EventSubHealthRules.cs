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

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Domain.Platform.Entities;

namespace NomNomzBot.Infrastructure.Platform.Eventing;

/// <summary>
/// The one rule for "is this channel's Twitch connection broken?". The admin overview, the system page and the
/// EventSub page all read it, so they always name the same number of broken channels.
/// </summary>
public static class EventSubHealthRules
{
    // The registry appends its own retry notes to Twitch's message; they say nothing to a reader.
    private const string RetryNotes = " [grants:";

    private static readonly Expression<Func<EventSubSubscription, bool>> BrokenTopic = s =>
        !s.Enabled || s.LastError != null || s.Status == "failed" || s.Status == "revoked";

    private static readonly Func<EventSubSubscription, bool> BrokenTopicCheck =
        BrokenTopic.Compile();

    /// <summary>True when Twitch does not deliver this topic as it should.</summary>
    public static bool IsBroken(EventSubSubscription topic) => BrokenTopicCheck(topic);

    /// <summary>
    /// Every channel in the EventSub registry, the broken ones first and then by name. Platform-plane rows
    /// (no broadcaster) belong to no channel and are left out.
    /// </summary>
    public static async Task<List<EventSubChannelHealth>> ReadAllAsync(
        IApplicationDbContext db,
        CancellationToken cancellationToken
    )
    {
        List<Guid> channelIds = await db
            .EventSubSubscriptions.Where(s => s.BroadcasterId != Guid.Empty)
            .Select(s => s.BroadcasterId)
            .Distinct()
            .ToListAsync(cancellationToken);

        List<EventSubSubscription> brokenTopics = await db
            .EventSubSubscriptions.AsNoTracking()
            .Where(s => s.BroadcasterId != Guid.Empty)
            .Where(BrokenTopic)
            .ToListAsync(cancellationToken);
        ILookup<Guid, EventSubSubscription> brokenByChannel = brokenTopics.ToLookup(s =>
            s.BroadcasterId
        );

        Dictionary<Guid, string> names = await db
            .Channels.Where(c => channelIds.Contains(c.Id))
            .Select(c => new { c.Id, c.User.DisplayName })
            .ToDictionaryAsync(c => c.Id, c => c.DisplayName, cancellationToken);

        HashSet<Guid> disconnected = await BotChannelAccessRules.DisconnectedChannelsAsync(
            db,
            cancellationToken
        );
        Dictionary<Guid, string> bannedBots = await ReadBannedBotsAsync(
            db,
            brokenTopics,
            cancellationToken
        );

        return
        [
            .. channelIds
                .Select(id => new EventSubChannelHealth(
                    id,
                    names.GetValueOrDefault(id, id.ToString()),
                    disconnected.Contains(id),
                    bannedBots.GetValueOrDefault(id),
                    brokenByChannel[id].Count(),
                    MainReason(brokenByChannel[id])
                ))
                .OrderByDescending(c => c.IsBroken)
                .ThenBy(c => c.ChannelDisplayName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(c => c.BroadcasterId),
        ];
    }

    // Only a channel whose topics carry a ban can have one, so only those are looked up one by one.
    private static async Task<Dictionary<Guid, string>> ReadBannedBotsAsync(
        IApplicationDbContext db,
        List<EventSubSubscription> brokenTopics,
        CancellationToken cancellationToken
    )
    {
        IEnumerable<Guid> candidates = brokenTopics
            .Where(s => s.LastError == BotChannelAccessRules.BannedReason)
            .Select(s => s.BroadcasterId)
            .Distinct();

        Dictionary<Guid, string> bannedBots = [];
        foreach (Guid id in candidates)
        {
            BotChannelAccess access = await BotChannelAccessRules.ReadAsync(
                db,
                id,
                cancellationToken
            );
            if (access.Ban is { } ban)
                bannedBots[id] = ban.BotUsername;
        }

        return bannedBots;
    }

    private static string? MainReason(IEnumerable<EventSubSubscription> brokenTopics) =>
        brokenTopics
            .GroupBy(ReasonOf)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => g.Key)
            .FirstOrDefault();

    private static string ReasonOf(EventSubSubscription topic)
    {
        if (string.IsNullOrWhiteSpace(topic.LastError))
            return topic.Status;

        int notes = topic.LastError.IndexOf(RetryNotes, StringComparison.Ordinal);
        return notes > 0 ? topic.LastError[..notes] : topic.LastError;
    }
}
