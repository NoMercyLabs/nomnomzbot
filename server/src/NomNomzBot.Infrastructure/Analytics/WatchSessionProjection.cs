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
using Microsoft.EntityFrameworkCore.ChangeTracking;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Analytics;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Domain.Analytics.Entities;

namespace NomNomzBot.Infrastructure.Analytics;

/// <summary>
/// Derives per-stream watch sessions from demonstrated presence (analytics.md §1.1, schema M.2). Twitch exposes no
/// per-viewer presence stream, so a session is derived: on a viewer's activity (chat/command/redemption) inside a
/// live window it opens (or extends) a session keyed by (channel, viewer, stream). The live window is resolved from
/// the durable stream history via <see cref="ILiveWindowResolver"/> (historically accurate on replay).
/// <see cref="WatchSession.PresenceConfirmed"/> flips once an activity lands ≥60s after the session start — the
/// anti-AFK basis the economy's watch-time earning consumes. Plain rollup — rebuild = remove + refold.
/// </summary>
public sealed class WatchSessionProjection(
    IApplicationDbContext db,
    ViewerResolver viewerResolver,
    ILiveWindowResolver liveWindow
) : IProjection
{
    private const int PresenceThresholdSeconds = 60;

    private static readonly HashSet<string> Subscribed = new(StringComparer.Ordinal)
    {
        "ChatMessageReceivedEvent",
        "CommandExecutedEvent",
        "RewardRedeemedEvent",
    };

    public string Name => "watch-session";
    public bool IsGlobal => false;
    public IReadOnlySet<string> SubscribedEventTypes => Subscribed;

    public async Task<Result> ApplyAsync(
        EventRecord @event,
        CancellationToken cancellationToken = default
    )
    {
        if (@event.BroadcasterId is not { } broadcasterId)
            return Result.Success();

        // Presence is only counted inside a live window — no covering stream, no session (§1.1).
        string? streamId = await liveWindow.GetCoveringStreamIdAsync(
            broadcasterId,
            @event.OccurredAt,
            cancellationToken
        );
        if (streamId is null)
            return Result.Success();

        (string Provider, string ExternalUserId, string Login, string Display)? identity =
            ViewerResolver.ParseIdentity(@event.PayloadJson);
        if (identity is null)
            return Result.Success();

        ViewerProfile? profile = await viewerResolver.ResolveAsync(
            broadcasterId,
            identity.Value.Provider,
            identity.Value.ExternalUserId,
            identity.Value.Login,
            identity.Value.Display,
            cancellationToken
        );
        if (profile is null)
            return Result.Success();

        WatchSession session = await GetOrOpenAsync(
            broadcasterId,
            profile,
            streamId,
            @event.OccurredAt,
            cancellationToken
        );

        bool isChatMessage = @event.EventType == "ChatMessageReceivedEvent";
        bool presenceThresholdMet =
            (@event.OccurredAt - session.StartedAt).TotalSeconds >= PresenceThresholdSeconds;

        // The OPEN session's EndedAt/DurationSeconds are extended via a CAS-guarded ExecuteUpdateAsync
        // instead of a plain tracked read-modify-write (S004h): two concurrent folds of the SAME
        // already-open session (e.g. the driver's tick racing a manual rebuild/replay) previously both read
        // the same stale EndedAt, each independently re-derived elapsed-since-StartedAt as ITS OWN
        // DurationSeconds, and both deltas were folded into ViewerProfile.TotalWatchSeconds below --
        // double-/over-counting the overlapping window instead of converging on the true wall-clock bound
        // (measured: 15 concurrent folds of one open session inflated ViewerProfile.TotalWatchSeconds to
        // 430s against a 150s real bound). The WHERE guard below only commits an extension while the row's
        // EndedAt still matches what THIS attempt last observed; a losing CAS re-reads the (now newer) row's
        // untracked, fresh state and retries, so the delta eventually folded is always the true,
        // non-overlapping extension of the CURRENT row.
        WatchSession trackedSession = session; // the identity-mapped instance GetOrOpenAsync returned
        WatchSession current = session; // this attempt's observed state -- reassigned fresh on each retry
        long watchSecondsDelta;
        long finalDurationSeconds;
        int finalMessageCount;
        bool finalPresenceConfirmed;
        DateTime finalEndedAt;
        long sessionId = session.Id;
        while (true)
        {
            DateTime observedEndedAt = current.EndedAt ?? current.StartedAt;
            watchSecondsDelta = (@event.OccurredAt > observedEndedAt) switch
            {
                true => (long)(@event.OccurredAt - observedEndedAt).TotalSeconds,
                false => 0,
            };
            finalEndedAt = watchSecondsDelta > 0 ? @event.OccurredAt : observedEndedAt;
            int messageIncrement = isChatMessage ? 1 : 0;
            finalDurationSeconds = current.DurationSeconds + watchSecondsDelta;
            finalMessageCount = current.MessageCountInSession + messageIncrement;
            finalPresenceConfirmed = current.PresenceConfirmed || presenceThresholdMet;
            DateTime? guardEndedAt = current.EndedAt;

            int updatedRows = await db
                .WatchSessions.IgnoreQueryFilters()
                .Where(s => s.Id == sessionId && s.EndedAt == guardEndedAt)
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(s => s.EndedAt, finalEndedAt)
                            .SetProperty(
                                s => s.DurationSeconds,
                                s => s.DurationSeconds + watchSecondsDelta
                            )
                            .SetProperty(
                                s => s.MessageCountInSession,
                                s => s.MessageCountInSession + messageIncrement
                            )
                            .SetProperty(
                                s => s.PresenceConfirmed,
                                s => s.PresenceConfirmed || presenceThresholdMet
                            ),
                    cancellationToken
                );

            if (updatedRows > 0)
                break;

            // Lost the CAS race -- another concurrent fold of this SAME session committed between our read
            // and our write attempt. Re-read the row's now-current state (untracked, so it reflects the
            // ACTUAL persisted row rather than the identity map's stale tracked instance) and retry.
            current = await db
                .WatchSessions.IgnoreQueryFilters()
                .AsNoTracking()
                .FirstAsync(s => s.Id == sessionId, cancellationToken);
        }

        // ExecuteUpdateAsync bypasses the change tracker, so keep the ORIGINAL tracked trackedSession
        // instance (the one GetOrOpenAsync's identity-mapped query would hand back to any later lookup of
        // this same row IN THIS UNIT OF WORK -- including a subsequent GetOrOpenAsync call, and the
        // caller's own reads) in sync with what was actually just persisted, without re-persisting it as a
        // redundant, potentially stale overwrite on a later SaveChangesAsync (mirrors the ViewerProfile
        // sync below).
        trackedSession.EndedAt = finalEndedAt;
        trackedSession.DurationSeconds = finalDurationSeconds;
        trackedSession.MessageCountInSession = finalMessageCount;
        trackedSession.PresenceConfirmed = finalPresenceConfirmed;
        if (db is DbContext dbSessionContext)
        {
            EntityEntry<WatchSession> sessionEntry = dbSessionContext.Entry(trackedSession);
            sessionEntry.Property(s => s.EndedAt).OriginalValue = finalEndedAt;
            sessionEntry.Property(s => s.EndedAt).IsModified = false;
            sessionEntry.Property(s => s.DurationSeconds).OriginalValue = finalDurationSeconds;
            sessionEntry.Property(s => s.DurationSeconds).IsModified = false;
            sessionEntry.Property(s => s.MessageCountInSession).OriginalValue = finalMessageCount;
            sessionEntry.Property(s => s.MessageCountInSession).IsModified = false;
            sessionEntry.Property(s => s.PresenceConfirmed).OriginalValue = finalPresenceConfirmed;
            sessionEntry.Property(s => s.PresenceConfirmed).IsModified = false;
        }

        // The per-viewer total (analytics M.1 — {user.watchtime}, community hours-watched, viewer-analytics
        // sort) is folded via an atomic DB-side increment rather than a read-modify-write on the tracked
        // `profile` instance: two concurrent sessions for the SAME viewer (e.g. the driver's tick racing a
        // manual rebuild) previously both read the same stale TotalWatchSeconds and one writer's delta was
        // silently lost when the other's SaveChangesAsync overwrote it.
        if (watchSecondsDelta > 0)
        {
            Guid profileId = profile.Id;
            await db
                .ViewerProfiles.IgnoreQueryFilters() // tenant-less projection-driver / rebuild scope
                .Where(p => p.Id == profileId)
                .ExecuteUpdateAsync(
                    setters =>
                        setters.SetProperty(
                            p => p.TotalWatchSeconds,
                            p => p.TotalWatchSeconds + watchSecondsDelta
                        ),
                    cancellationToken
                );

            // ExecuteUpdateAsync bypasses the change tracker, so keep the tracked `profile` instance's
            // in-memory value in sync (any later read of it in this same unit of work must not see stale
            // data) without re-persisting it as a redundant, potentially stale overwrite on a later
            // SaveChangesAsync in this same request.
            profile.TotalWatchSeconds += watchSecondsDelta;
            if (db is DbContext dbContext)
            {
                EntityEntry<ViewerProfile> entry = dbContext.Entry(profile);
                entry.Property(p => p.TotalWatchSeconds).OriginalValue = profile.TotalWatchSeconds;
                entry.Property(p => p.TotalWatchSeconds).IsModified = false;
            }
        }

        return Result.Success();
    }

    public async Task<Result> ResetAsync(
        Guid? broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        List<WatchSession> rows = await (
            broadcasterId switch
            {
                { } id => db.WatchSessions.Where(s => s.BroadcasterId == id),
                _ => db.WatchSessions,
            }
        ).ToListAsync(cancellationToken);
        db.WatchSessions.RemoveRange(rows);

        // This projection OWNS ViewerProfile.TotalWatchSeconds (it folds it in ApplyAsync), so it also zeroes it on a
        // rebuild — ViewerProfileProjection must not, or a partial rebuild of either projection would desync the field.
        List<ViewerProfile> profiles = await (
            broadcasterId switch
            {
                { } pid => db.ViewerProfiles.Where(p => p.BroadcasterId == pid),
                _ => db.ViewerProfiles,
            }
        ).ToListAsync(cancellationToken);
        foreach (ViewerProfile profile in profiles)
            profile.TotalWatchSeconds = 0;

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    private async Task<WatchSession> GetOrOpenAsync(
        Guid broadcasterId,
        ViewerProfile profile,
        string streamId,
        DateTime at,
        CancellationToken ct
    )
    {
        // IgnoreQueryFilters: tenant-less projection-driver / rebuild scope — the ITenantScoped filter would hide
        // the open session just committed for this (broadcaster, viewer, stream), causing a re-insert attempt.
        WatchSession? session = await db
            .WatchSessions.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                s =>
                    s.BroadcasterId == broadcasterId
                    && s.ViewerUserId == profile.ViewerUserId
                    && s.StreamId == streamId,
                ct
            );
        if (session is not null)
            return session;

        session = new()
        {
            BroadcasterId = broadcasterId,
            ViewerProfileId = profile.Id,
            ViewerUserId = profile.ViewerUserId,
            StreamId = streamId,
            StartedAt = at,
            EndedAt = at,
            CreatedAt = at,
        };
        db.WatchSessions.Add(session);
        try
        {
            await db.SaveChangesAsync(ct);
            return session;
        }
        catch (DbUpdateException)
        {
            // A concurrent GetOrOpenAsync won the unique-index race for this (broadcaster, viewer, stream) —
            // this attempt's row was rejected. Detach it (it is not the row EF's identity map should hand
            // back) and re-read the winner's row so every caller converges on the SAME session.
            if (db is DbContext dbContext)
                dbContext.Entry(session).State = EntityState.Detached;

            WatchSession? winner = await db
                .WatchSessions.IgnoreQueryFilters()
                .FirstOrDefaultAsync(
                    s =>
                        s.BroadcasterId == broadcasterId
                        && s.ViewerUserId == profile.ViewerUserId
                        && s.StreamId == streamId,
                    ct
                );
            return winner
                ?? throw new InvalidOperationException(
                    $"WatchSession unique-index conflict for broadcaster {broadcasterId}, viewer "
                        + $"{profile.ViewerUserId}, stream {streamId} but no winning row could be re-read."
                );
        }
    }
}
