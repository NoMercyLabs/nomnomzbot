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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Music.Entities;

namespace NomNomzBot.Infrastructure.Music;

/// <summary>
/// CRUD for a channel's blocked song-request tracks (the legacy <c>!bansong</c> list). The block is a
/// per-tenant URI match; <see cref="MusicService.AddToQueueAsync"/> consults <see cref="IsBlockedAsync"/>
/// on every admission. Unblocking soft-deletes (SoftDeleteInterceptor); the filtered unique index only
/// covers live rows, so a track can be re-blocked after an unblock.
/// </summary>
public sealed class BlockedTrackService(IApplicationDbContext db) : IBlockedTrackService
{
    public async Task<Result<BlockedTrackDto>> BlockAsync(
        Guid broadcasterId,
        BlockTrackRequest request,
        CancellationToken ct = default
    )
    {
        if (
            string.IsNullOrWhiteSpace(request.Provider)
            || string.IsNullOrWhiteSpace(request.TrackUri)
            || string.IsNullOrWhiteSpace(request.Title)
        )
            return Result.Failure<BlockedTrackDto>(
                "A block needs a provider, a track URI, and a title.",
                "VALIDATION_FAILED"
            );

        // Idempotent: an existing live block for this URI is the answer, never a duplicate insert
        // (the filtered unique index would 500 on one).
        BlockedTrack? existing = await db.BlockedTracks.FirstOrDefaultAsync(
            b =>
                b.BroadcasterId == broadcasterId
                && b.Provider == request.Provider
                && b.TrackUri == request.TrackUri,
            ct
        );
        if (existing is not null)
            return Result.Success(ToDto(existing));

        BlockedTrack block = new()
        {
            BroadcasterId = broadcasterId,
            Provider = request.Provider,
            TrackUri = request.TrackUri,
            Title = request.Title,
            Reason = request.Reason,
            BlockedByUserId = request.BlockedByUserId,
        };
        db.BlockedTracks.Add(block);
        await db.SaveChangesAsync(ct);
        return Result.Success(ToDto(block));
    }

    public async Task<Result> UnblockAsync(
        Guid broadcasterId,
        Guid blockedTrackId,
        CancellationToken ct = default
    )
    {
        BlockedTrack? block = await db.BlockedTracks.FirstOrDefaultAsync(
            b => b.BroadcasterId == broadcasterId && b.Id == blockedTrackId,
            ct
        );
        if (block is null)
            return Result.Failure("Blocked track not found.", "NOT_FOUND");

        db.BlockedTracks.Remove(block); // soft-deleted by SoftDeleteInterceptor
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result<BlockedTrackDto>> FindAsync(
        Guid broadcasterId,
        string? song,
        CancellationToken ct = default
    )
    {
        string wanted = (song ?? string.Empty).Trim();
        string wantedLower = wanted.ToLowerInvariant();
        // A blank name is part of every title, so it reads as "the newest one" below.
        List<BlockedTrack> matches = await db
            .BlockedTracks.Where(b =>
                b.BroadcasterId == broadcasterId
                && (b.TrackUri == wanted || b.Title.ToLower().Contains(wantedLower))
            )
            .OrderByDescending(b => b.CreatedAt)
            .ToListAsync(ct);
        if (matches.Count == 0)
            return Result.Failure<BlockedTrackDto>(
                wanted switch
                {
                    "" => "No song is banned.",
                    _ => $"No banned song matches \"{wanted}\". The Music page lists them.",
                },
                "NOT_FOUND"
            );

        BlockedTrack? exact =
            matches.Find(b => b.TrackUri == wanted)
            ?? matches.Find(b =>
                string.Equals(b.Title, wanted, StringComparison.OrdinalIgnoreCase)
            );
        if (exact is not null || wanted.Length == 0 || matches.Count == 1)
            return Result.Success(ToDto(exact ?? matches[0]));

        string titles = string.Join(", ", matches.Take(3).Select(b => $"\"{b.Title}\""));
        return Result.Failure<BlockedTrackDto>(
            $"More than one banned song matches \"{wanted}\": {titles}. Give more of the title, or the link.",
            "VALIDATION_FAILED"
        );
    }

    public async Task<Result<PagedList<BlockedTrackDto>>> ListAsync(
        Guid broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        IQueryable<BlockedTrack> query = db
            .BlockedTracks.Where(b => b.BroadcasterId == broadcasterId)
            .OrderByDescending(b => b.CreatedAt);

        int total = await query.CountAsync(ct);
        List<BlockedTrack> page = await query
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);

        List<BlockedTrackDto> items = [.. page.Select(ToDto)];
        return Result.Success(
            new PagedList<BlockedTrackDto>(items, pagination.Page, pagination.PageSize, total)
        );
    }

    public Task<bool> IsBlockedAsync(
        Guid broadcasterId,
        string trackUri,
        CancellationToken ct = default
    ) =>
        db.BlockedTracks.AnyAsync(
            b => b.BroadcasterId == broadcasterId && b.TrackUri == trackUri,
            ct
        );

    public Task<int> CountByBlockerAsync(
        Guid broadcasterId,
        string blockedByUserId,
        CancellationToken ct = default
    ) =>
        db.BlockedTracks.CountAsync(
            b => b.BroadcasterId == broadcasterId && b.BlockedByUserId == blockedByUserId,
            ct
        );

    private static BlockedTrackDto ToDto(BlockedTrack b) =>
        new(b.Id, b.Provider, b.TrackUri, b.Title, b.Reason, b.BlockedByUserId, b.CreatedAt);
}
