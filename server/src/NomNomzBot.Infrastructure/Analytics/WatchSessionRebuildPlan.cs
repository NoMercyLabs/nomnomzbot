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
using NomNomzBot.Domain.Analytics.Entities;

namespace NomNomzBot.Infrastructure.Analytics;

/// <summary>What a rebuild does with a watch session.</summary>
internal enum WatchSessionFate
{
    /// <summary>The journal still holds the activity: removed here and folded again.</summary>
    Rebuilt,

    /// <summary>No longer in the journal and inside its stream: kept as it is.</summary>
    Kept,

    /// <summary>Kept, and cut to the time its stream ran.</summary>
    Clipped,

    /// <summary>Kept, and given the stream it overlaps most.</summary>
    Matched,

    /// <summary>Kept without a stream, so it counts no watch time and pays nothing.</summary>
    WithoutStream,
}

/// <summary>
/// Decides, for one channel, which watch sessions a rebuild from the journal can make again and what happens to
/// the others. Making the plan changes nothing; <see cref="Apply"/> queues the changes and the caller saves.
/// </summary>
internal sealed class WatchSessionRebuildPlan
{
    private readonly List<Step> _steps;

    private WatchSessionRebuildPlan(List<Step> steps) => _steps = steps;

    private sealed record Step(
        WatchSession Session,
        WatchSessionFate Fate,
        string? StreamId,
        DateTime Start,
        DateTime End
    );

    public int Count(WatchSessionFate fate) => _steps.Count(step => step.Fate == fate);

    public static async Task<WatchSessionRebuildPlan> CreateAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        IReadOnlyCollection<string> activityTypes,
        CancellationToken ct
    )
    {
        List<WatchSession> sessions = await db
            .WatchSessions.IgnoreQueryFilters()
            .Where(session => session.BroadcasterId == broadcasterId)
            .ToListAsync(ct);
        if (sessions.Count == 0)
            return new([]);

        // A session starts at the moment of an activity, so that activity in the journal means it can be rebuilt.
        HashSet<long> rebuildable = await FindRebuildableAsync(
            db,
            broadcasterId,
            [.. activityTypes],
            ct
        );

        List<StreamSpan> streams = (rebuildable.Count < sessions.Count) switch
        {
            true => await StreamSpan.LoadAsync(db, broadcasterId, ct),
            false => [],
        };
        return new([
            .. sessions.Select(session =>
                rebuildable.Contains(session.Id) switch
                {
                    true => new Step(
                        session,
                        WatchSessionFate.Rebuilt,
                        session.StreamId,
                        session.StartedAt,
                        EndOf(session)
                    ),
                    false => Keep(session, streams),
                }
            ),
        ]);
    }

    /// <summary>The sessions whose first activity, by that same viewer, is still in the journal.</summary>
    private static async Task<HashSet<long>> FindRebuildableAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        List<string> types,
        CancellationToken ct
    )
    {
        var starts = await (
            from session in db.WatchSessions.IgnoreQueryFilters()
            join row in db.EventJournals.IgnoreQueryFilters()
                on session.StartedAt equals row.OccurredAt
            where
                session.BroadcasterId == broadcasterId
                && row.BroadcasterId == broadcasterId
                && types.Contains(row.EventType)
            select new
            {
                session.Id,
                session.ViewerUserId,
                row.Payload,
            }
        ).ToListAsync(ct);
        if (starts.Count == 0)
            return [];

        var identities = await db
            .UserIdentities.IgnoreQueryFilters()
            .Where(identity =>
                db.WatchSessions.IgnoreQueryFilters()
                    .Any(session =>
                        session.BroadcasterId == broadcasterId
                        && session.ViewerUserId == identity.UserId
                    )
            )
            .Select(identity => new { identity.UserId, PlatformId = identity.ProviderUserId })
            .ToListAsync(ct);
        var profiles = await db
            .ViewerProfiles.IgnoreQueryFilters()
            .Where(profile => profile.BroadcasterId == broadcasterId)
            .Select(profile => new
            {
                UserId = profile.ViewerUserId,
                PlatformId = profile.ViewerTwitchUserId,
            })
            .ToListAsync(ct);
        ILookup<Guid, string> platformIds = identities
            .Concat(profiles)
            .ToLookup(known => known.UserId, known => known.PlatformId);

        // A sealed payload does not say who it was; then the exact moment has to be enough.
        return
        [
            .. starts
                .Where(start =>
                    ViewerResolver.ParseIdentity(start.Payload) is not { } actor
                    || platformIds[start.ViewerUserId].Contains(actor.ExternalUserId)
                )
                .Select(start => start.Id),
        ];
    }

    /// <summary>Queues the plan on the context and returns the watch time left per viewer.</summary>
    public IReadOnlyDictionary<Guid, long> Apply(IApplicationDbContext db)
    {
        db.WatchSessions.RemoveRange(
            _steps.Where(step => step.Fate == WatchSessionFate.Rebuilt).Select(step => step.Session)
        );

        Dictionary<Guid, long> watched = [];
        IEnumerable<IGrouping<(Guid ViewerUserId, string? StreamId), Step>> kept = _steps
            .Where(step => step.Fate != WatchSessionFate.Rebuilt)
            .GroupBy(step => (step.Session.ViewerUserId, step.StreamId));
        foreach (IGrouping<(Guid ViewerUserId, string? StreamId), Step> group in kept)
        {
            if (group.Key.StreamId is null)
            {
                foreach (Step step in group)
                    Write(step.Session, null, step.Start, step.End, seconds: 0);
                continue;
            }

            // One session per viewer and stream: what was matched to the same stream becomes one.
            WatchSession first = group.First().Session;
            List<WatchSession> doubles = [.. group.Skip(1).Select(step => step.Session)];
            first.MessageCountInSession += doubles.Sum(session => session.MessageCountInSession);
            first.PresenceConfirmed |= doubles.Exists(session => session.PresenceConfirmed);
            DateTime start = group.Min(step => step.Start);
            DateTime end = group.Max(step => step.End);
            Write(first, group.Key.StreamId, start, end, (long)(end - start).TotalSeconds);
            db.WatchSessions.RemoveRange(doubles);

            watched[group.Key.ViewerUserId] =
                watched.GetValueOrDefault(group.Key.ViewerUserId) + first.DurationSeconds;
        }
        return watched;
    }

    private static void Write(
        WatchSession session,
        string? streamId,
        DateTime start,
        DateTime end,
        long seconds
    )
    {
        session.StreamId = streamId;
        session.StartedAt = start;
        session.EndedAt = end;
        session.DurationSeconds = seconds;
    }

    private static Step Keep(WatchSession session, List<StreamSpan> streams)
    {
        DateTime end = EndOf(session);
        (DateTime Start, DateTime End)? own = streams
            .Find(stream => stream.Id == session.StreamId)
            ?.Clip(session.StartedAt, end);
        if (own is { } part)
        {
            WatchSessionFate fate =
                part == (session.StartedAt, end) ? WatchSessionFate.Kept : WatchSessionFate.Clipped;
            return new(session, fate, session.StreamId, part.Start, part.End);
        }

        Step? matched = streams
            .Select(stream => (stream.Id, Part: stream.Clip(session.StartedAt, end)))
            .Where(candidate => candidate.Part is not null)
            .Select(candidate => (candidate.Id, Part: candidate.Part.GetValueOrDefault()))
            .OrderByDescending(candidate => candidate.Part.End - candidate.Part.Start)
            .Select(candidate => new Step(
                session,
                WatchSessionFate.Matched,
                candidate.Id,
                candidate.Part.Start,
                candidate.Part.End
            ))
            .FirstOrDefault();
        return matched
            ?? new(session, WatchSessionFate.WithoutStream, null, session.StartedAt, end);
    }

    /// <summary>The end of a session; one that was never closed ends after the time it counted.</summary>
    internal static DateTime EndOf(WatchSession session) =>
        session.EndedAt ?? session.StartedAt.AddSeconds(session.DurationSeconds);
}
