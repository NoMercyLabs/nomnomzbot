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
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// When each person was last punished for behaviour in one channel, on one platform, and nobody undid it:
/// a ban, a moderator's timeout, a held message a moderator denied, or a message removed by the spam
/// defence or by a moderator on the dashboard. What the stored rows cannot tell apart from a game is left
/// out: a timeout signed by the channel owner, and every timeout outside Twitch.
/// </summary>
internal static class UpheldStrikes
{
    // Only the value: the spacing of the stored JSON differs where Postgres rewrote it.
    private const string UnbanMarker = "\"unban\"";

    /// <summary>A removal by the spam defence that counts. An account-age limit is nothing the person did.</summary>
    public static readonly Expression<Func<SpamDetection, bool>> IsSpamStrike = detection =>
        !detection.WasDryRun
        && detection.Outcome >= SpamOutcome.DeleteAndQueue
        && detection.OverturnedAt == null
        && detection.DeletedAt == null
        && !detection.Signals.Contains(nameof(ContentSignal.AccountAgeGate));

    /// <summary>Days since the person's last strike; <see cref="double.MaxValue"/> when there is none.</summary>
    public static double DaysSince(
        IReadOnlyDictionary<string, DateTime> lastStrikes,
        string platformUserId,
        DateTime now
    ) =>
        lastStrikes.TryGetValue(platformUserId, out DateTime struckAt) switch
        {
            true => (now - struckAt).TotalDays,
            false => double.MaxValue,
        };

    /// <summary>The last strike of each person who has one, keyed by platform id.</summary>
    public static async Task<IReadOnlyDictionary<string, DateTime>> LastAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        string provider,
        IReadOnlyList<string> platformUserIds,
        CancellationToken ct
    )
    {
        List<Act> acts = await HistoryAsync(db, broadcasterId, provider, platformUserIds, ct);
        if (provider != AuthEnums.Platform.Twitch)
            acts.AddRange(
                await DashboardUnbansAsync(db, broadcasterId, provider, platformUserIds, ct)
            );

        Dictionary<string, DateTime> last = new(StringComparer.Ordinal);
        foreach ((string person, DateTime at) in Standing(acts))
            Keep(last, person, at);

        foreach (
            (string person, DateTime at) in await SpamRemovalsAsync(
                db,
                broadcasterId,
                provider,
                platformUserIds,
                acts,
                ct
            )
        )
            Keep(last, person, at);

        foreach (
            (string person, DateTime at) in await ModeratorDeletionsAsync(
                db,
                broadcasterId,
                provider,
                platformUserIds,
                ct
            )
        )
            Keep(last, person, at);

        return last;
    }

    private static void Keep(Dictionary<string, DateTime> last, string person, DateTime at)
    {
        if (!last.TryGetValue(person, out DateTime known) || at > known)
            last[person] = at;
    }

    /// <summary>The punishments still in force: each unban lifts the latest ban or timeout before it.</summary>
    private static IEnumerable<(string Person, DateTime At)> Standing(IReadOnlyList<Act> acts)
    {
        foreach (IGrouping<string, Act> person in acts.GroupBy(act => act.Person))
        {
            Stack<Act> open = new();
            foreach (Act act in person.OrderBy(act => act.At))
            {
                if (act.Kind == ModerationHistoryEntryKinds.Unban)
                    open.TryPop(out _);
                else if (act.Kind == ModerationHistoryEntryKinds.AutoModDenied)
                    yield return (person.Key, act.At);
                else
                    open.Push(act);
            }

            foreach (Act act in open.Where(act => act.Counts))
                yield return (person.Key, act.At);
        }
    }

    private static async Task<List<Act>> HistoryAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        string provider,
        IReadOnlyList<string> platformUserIds,
        CancellationToken ct
    )
    {
        bool isTwitch = provider == AuthEnums.Platform.Twitch;
        IQueryable<Guid> people = isTwitch switch
        {
            true => db
                .Users.Where(user =>
                    user.TwitchUserId != null && platformUserIds.Contains(user.TwitchUserId)
                )
                .Select(user => user.Id),
            false => db
                .UserIdentities.Where(identity =>
                    identity.Provider == provider
                    && platformUserIds.Contains(identity.ProviderUserId)
                )
                .Select(identity => identity.UserId),
        };
        // Who erased their data is judged by their strikes from the first line back.
        IQueryable<Guid> gone = PersonAccountRows
            .MarksOf(db, provider, platformUserIds)
            .Select(mark => mark.UserId);
        string[] kinds =
        [
            ModerationHistoryEntryKinds.Ban,
            ModerationHistoryEntryKinds.Timeout,
            ModerationHistoryEntryKinds.Unban,
            ModerationHistoryEntryKinds.AutoModDenied,
        ];
        var rows = await db
            .ModerationHistoryEntries.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(entry =>
                entry.BroadcasterId == broadcasterId
                && entry.Provider == provider
                && (people.Contains(entry.SubjectUserId) || gone.Contains(entry.SubjectUserId))
                && platformUserIds.Contains(entry.SubjectTwitchUserId)
                && kinds.Contains(entry.ActionType)
            )
            .Select(entry => new
            {
                entry.SubjectTwitchUserId,
                entry.ActionType,
                entry.ModeratorTwitchUserId,
                entry.OccurredAt,
            })
            .ToListAsync(ct);
        if (rows.Count == 0)
            return [];

        // The bot's games, commands and rewards time people out in the owner's name.
        string? owner = await db
            .Channels.IgnoreQueryFilters()
            .Where(channel => channel.Id == broadcasterId)
            .Select(channel => channel.TwitchChannelId)
            .FirstOrDefaultAsync(ct);

        return
        [
            .. rows.Select(row => new Act(
                row.SubjectTwitchUserId,
                row.ActionType,
                row.OccurredAt,
                row.ActionType != ModerationHistoryEntryKinds.Timeout
                    || (
                        isTwitch
                        && row.ModeratorTwitchUserId is not null
                        && row.ModeratorTwitchUserId != owner
                    )
            )),
        ];
    }

    // Kick and YouTube send no unban event, so an unban made on the dashboard is read from the action log.
    private static async Task<List<Act>> DashboardUnbansAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        string provider,
        IReadOnlyList<string> platformUserIds,
        CancellationToken ct
    )
    {
        var rows = await db
            .Records.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(record =>
                record.BroadcasterId == broadcasterId
                && record.RecordType == ModerationActionRecord.RecordType
                && record.DeletedAt == null
                && record.Data.Contains(UnbanMarker)
            )
            .Select(record => new { record.Data, record.CreatedAt })
            .ToListAsync(ct);

        List<Act> unbans = [];
        foreach (var row in rows)
        {
            ModerationActionData? action = JsonSerializer.Deserialize<ModerationActionData>(
                row.Data
            );
            if (
                action?.Action == ModerationHistoryEntryKinds.Unban
                && action.Provider == provider
                && action.TargetUserId is { } target
                && platformUserIds.Contains(target)
            )
                unbans.Add(
                    new Act(target, ModerationHistoryEntryKinds.Unban, row.CreatedAt, false)
                );
        }

        return unbans;
    }

    private static async Task<List<(string Person, DateTime At)>> SpamRemovalsAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        string provider,
        IReadOnlyList<string> platformUserIds,
        IReadOnlyList<Act> acts,
        CancellationToken ct
    )
    {
        var rows = await db
            .SpamDetections.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(detection =>
                detection.BroadcasterId == broadcasterId
                && platformUserIds.Contains(detection.SubjectPlatformUserId)
                && detection.Provider == provider
            )
            .Where(IsSpamStrike)
            .Select(detection => new
            {
                detection.SubjectPlatformUserId,
                detection.Outcome,
                detection.DetectedAt,
            })
            .ToListAsync(ct);

        return
        [
            .. rows.Where(row =>
                    !(
                        row.Outcome == SpamOutcome.DeleteAndEscalate
                        && acts.Any(act =>
                            act.Person == row.SubjectPlatformUserId
                            && act.Kind == ModerationHistoryEntryKinds.Unban
                            && act.At >= row.DetectedAt
                        )
                    )
                )
                .Select(row => (row.SubjectPlatformUserId, row.DetectedAt)),
        ];
    }

    private static async Task<List<(string Person, DateTime At)>> ModeratorDeletionsAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        string provider,
        IReadOnlyList<string> platformUserIds,
        CancellationToken ct
    )
    {
        var removed = await db
            .ChatMessages.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(message =>
                message.BroadcasterId == broadcasterId
                && platformUserIds.Contains(message.UserId)
                && message.Provider == provider
                && message.DeletedAt != null
            )
            .Select(message => new
            {
                message.Id,
                message.UserId,
                message.DeletedAt,
            })
            .ToListAsync(ct);
        if (removed.Count == 0)
            return [];

        List<string> wanted = [.. removed.Select(line => ChatAuditActionData.Deletion(line.Id))];
        HashSet<string> recorded =
        [
            .. await db
                .Records.IgnoreQueryFilters()
                .AsNoTracking()
                .Where(record =>
                    record.BroadcasterId == broadcasterId
                    && record.RecordType == ChatAuditActionData.RecordType
                    && record.DeletedAt == null
                    && wanted.Contains(record.Data)
                )
                .Select(record => record.Data)
                .ToListAsync(ct),
        ];

        return
        [
            .. removed
                .Where(line => recorded.Contains(ChatAuditActionData.Deletion(line.Id)))
                .Select(line => (line.UserId, line.DeletedAt!.Value)),
        ];
    }

    private sealed record Act(string Person, string Kind, DateTime At, bool Counts);
}
