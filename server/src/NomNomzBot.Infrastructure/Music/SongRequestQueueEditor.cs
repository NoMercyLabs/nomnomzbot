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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Music;

/// <inheritdoc />
public sealed class SongRequestQueueEditor(
    IMusicService music,
    ISongRequestQueueStore queueStore,
    ISongRequestQueuePersistence queuePersistence,
    IBlockedTrackService blockedTracks,
    RemovedSongRequestStore removedSongs,
    IEventBus eventBus
) : ISongRequestQueueEditor
{
    public async Task<Result> RemoveAsync(
        string broadcasterId,
        QueuedSongRef song,
        CancellationToken cancellationToken = default
    )
    {
        RemovedSongRequest? target = Find(broadcasterId, song);
        if (target is null)
            return NotQueued(song);

        bool removed = await music.RemoveFromQueueAsync(
            broadcasterId,
            target.Position,
            cancellationToken
        );
        // The music service keeps a removed song for the undo, whoever asked for the removal.
        return removed ? Result.Success() : NotQueued(song);
    }

    public async Task<Result> PromoteAsync(
        string broadcasterId,
        QueuedSongRef song,
        CancellationToken cancellationToken = default
    )
    {
        RemovedSongRequest? target = Find(broadcasterId, song);
        if (target is null)
            return NotQueued(song);

        bool moved = await music.PromoteToTopAsync(
            broadcasterId,
            target.Position,
            cancellationToken
        );
        return moved ? Result.Success() : NotQueued(song);
    }

    public async Task<Result> MoveAsync(
        string broadcasterId,
        QueuedSongRef song,
        int toPosition,
        CancellationToken cancellationToken = default
    )
    {
        RemovedSongRequest? target = Find(broadcasterId, song);
        if (target is null)
            return NotQueued(song);

        // The queue can be shorter than the one the moderator saw.
        int lastPosition = (queueStore.TryGet(broadcasterId)?.Count ?? 0) - 1;
        int destination = song.HasCode ? Math.Min(toPosition, lastPosition) : toPosition;

        return await music.MoveAsync(
            broadcasterId,
            target.Position,
            destination,
            cancellationToken
        );
    }

    public async Task<Result<BlockedTrackDto>> BanAsync(
        string broadcasterId,
        QueuedSongRef song,
        string? moderatorUserId,
        string? reason = null,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Result.Failure<BlockedTrackDto>("Invalid channel id.", "VALIDATION_FAILED");

        RemovedSongRequest? seen = Find(broadcasterId, song);
        if (seen is null)
            return Result.Failure<BlockedTrackDto>(NotQueuedMessage(song), "NOT_FOUND");

        // An older ban of the same song is not part of this action, so an undo must leave it alone.
        bool wasBannedBefore = await blockedTracks.IsBlockedAsync(
            tenantId,
            seen.Entry.TrackUri,
            cancellationToken
        );

        // The queue may have moved during that read, so the same request is looked up again.
        RemovedSongRequest? target = FindEntry(broadcasterId, seen.Entry);
        if (target is null)
            return Result.Failure<BlockedTrackDto>(NotQueuedMessage(song), "NOT_FOUND");

        Result<BlockedTrackDto> banned = await music.BanQueuedTrackAsync(
            broadcasterId,
            target.Position,
            moderatorUserId,
            reason,
            cancellationToken
        );
        if (banned.IsFailure)
            return banned;

        removedSongs.Remember(
            broadcasterId,
            target with
            {
                BlockedTrackId = wasBannedBefore ? null : banned.Value.Id,
            }
        );
        return banned;
    }

    public async Task<Result> RestoreAsync(
        string broadcasterId,
        string code,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Result.Failure("Invalid channel id.", "VALIDATION_FAILED");

        RemovedSongRequest? removed = removedSongs.Take(broadcasterId, code);
        if (removed is null)
            return Result.Failure("That song can no longer be put back.", "NOT_FOUND");

        return await RestoreSongAsync(tenantId, broadcasterId, removed, cancellationToken);
    }

    public async Task<Result<int>> RestoreNewestAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Result.Failure<int>("Invalid channel id.", "VALIDATION_FAILED");

        int restored = 0;
        Result failure = Result.Failure(
            "No song was taken out of the queue in the last two minutes.",
            "NOT_FOUND"
        );
        foreach (RemovedSongRequest removed in removedSongs.TakeNewest(broadcasterId))
        {
            Result result = await RestoreSongAsync(
                tenantId,
                broadcasterId,
                removed,
                cancellationToken
            );
            if (result.IsSuccess)
                restored++;
            else
                failure = result;
        }

        if (restored == 0)
            return Result.Failure<int>(failure.ErrorMessage, failure.ErrorCode);

        return Result.Success(restored);
    }

    private async Task<Result> RestoreSongAsync(
        Guid tenantId,
        string broadcasterId,
        RemovedSongRequest removed,
        CancellationToken cancellationToken
    )
    {
        if (removed.BlockedTrackId is { } blockedTrackId)
        {
            // NOT_FOUND: someone lifted the ban by hand already, which is what the undo wants.
            Result unblocked = await blockedTracks.UnblockAsync(
                tenantId,
                blockedTrackId,
                cancellationToken
            );
            if (unblocked.IsFailure && unblocked.ErrorCode != "NOT_FOUND")
                return unblocked;
        }

        using (await queueStore.AcquireHandoverLockAsync(broadcasterId, cancellationToken))
        {
            if (!PutBack(broadcasterId, removed))
                return Result.Failure("That song is in the queue again.", "DUPLICATE_TRACK");

            await queuePersistence.SyncAsync(
                broadcasterId,
                queueStore.GetOrCreate(broadcasterId).GetSnapshot(),
                cancellationToken,
                queueStore.GetInFlight(broadcasterId)
            );
        }

        await eventBus.PublishAsync(
            new SongRequestQueueChangedEvent
            {
                BroadcasterId = tenantId,
                Items = music.SnapshotQueue(broadcasterId),
            },
            cancellationToken
        );
        return Result.Success();
    }

    /// <summary>
    /// Inserts the request at its old place. False when the song, or its code, is in the queue already. The
    /// caller holds the channel's hand-over lock.
    /// </summary>
    private bool PutBack(string broadcasterId, RemovedSongRequest removed)
    {
        SongRequestEntry entry = removed.Entry;
        SongRequestEntry? inFlight = queueStore.GetInFlight(broadcasterId);
        bool inserted = queueStore
            .GetOrCreate(broadcasterId)
            .TryInsertUnique(
                removed.OwnerKey,
                entry,
                removed.Position,
                queued =>
                    queued.Code == entry.Code
                    || string.Equals(
                        queued.TrackUri,
                        entry.TrackUri,
                        StringComparison.OrdinalIgnoreCase
                    ),
                queued => ReferenceEquals(queued, inFlight)
            );
        if (!inserted)
            return false;

        // The removal armed a skip for a song the player still held. The song plays again, so the skip goes.
        bool playerStillHoldsIt = queueStore.TryConsumeRetraction(broadcasterId, entry.TrackUri);
        if (playerStillHoldsIt && removed.WasInFlight && inFlight is null)
            queueStore.SetInFlight(broadcasterId, entry);

        return true;
    }

    /// <summary>The song a moderator pointed at: by its code when there is one, else by its position.</summary>
    private RemovedSongRequest? Find(string broadcasterId, QueuedSongRef song)
    {
        IReadOnlyList<(SongRequestEntry Item, int Rank, string OwnerKey)> queued = Snapshot(
            broadcasterId
        );
        SongRequestEntry? entry = song.HasCode switch
        {
            true => queued
                .Select(row => row.Item)
                .FirstOrDefault(item =>
                    string.Equals(item.Code, song.Code, StringComparison.OrdinalIgnoreCase)
                ),
            false => queued.Select(row => row.Item).ElementAtOrDefault(song.Position),
        };

        return entry is null ? null : FindEntry(broadcasterId, entry);
    }

    private RemovedSongRequest? FindEntry(string broadcasterId, SongRequestEntry entry)
    {
        IReadOnlyList<(SongRequestEntry Item, int Rank, string OwnerKey)> queued = Snapshot(
            broadcasterId
        );
        for (int position = 0; position < queued.Count; position++)
        {
            if (!ReferenceEquals(queued[position].Item, entry))
                continue;

            bool isInFlight = ReferenceEquals(queueStore.GetInFlight(broadcasterId), entry);
            return new(entry, queued[position].OwnerKey, position, isInFlight, null);
        }

        return null;
    }

    private IReadOnlyList<(SongRequestEntry Item, int Rank, string OwnerKey)> Snapshot(
        string broadcasterId
    ) => queueStore.TryGet(broadcasterId)?.GetSnapshot() ?? [];

    private static Result NotQueued(QueuedSongRef song) =>
        Result.Failure(NotQueuedMessage(song), "NOT_FOUND");

    private static string NotQueuedMessage(QueuedSongRef song) =>
        song.HasCode switch
        {
            true => "That song is no longer in the queue.",
            false => $"No queue item at position {song.Position}.",
        };
}
