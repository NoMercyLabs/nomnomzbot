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

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Music;

/// <summary>
/// Reads the <c>SongRequest</c> rows <c>MusicService</c> writes on every accepted request. The requester name
/// is resolved from the user table by platform id; an unknown id falls back to the id itself so a row is never
/// dropped for lack of a profile.
/// </summary>
public sealed class MusicHistoryReader(IApplicationDbContext db) : IMusicHistoryReader
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public async Task<Result<List<SongHistoryItemDto>>> GetRecentAsync(
        Guid broadcasterId,
        int limit,
        CancellationToken cancellationToken = default
    )
    {
        var rows = await db
            .Records.AsNoTracking()
            .Where(r =>
                r.BroadcasterId == broadcasterId && r.RecordType == SongRequestHistory.RecordType
            )
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.Id)
            .Take(limit)
            .Select(r => new
            {
                r.Provider,
                r.UserId,
                r.Data,
                r.CreatedAt,
            })
            .ToListAsync(cancellationToken);

        Dictionary<(string Platform, string Id), User> people = await db.HoldersOfAccountsAsync(
            db.Users.AsNoTracking(),
            rows.Select(r => (r.Provider, r.UserId)),
            cancellationToken
        );

        List<SongHistoryItemDto> items = [];
        foreach (var row in rows)
        {
            SongRequestHistory? track = Deserialize(row.Data);
            if (track is null)
                continue;

            User? requester = people.GetValueOrDefault((row.Provider, row.UserId));
            items.Add(
                new SongHistoryItemDto(
                    track.TrackName,
                    track.Artist,
                    track.ImageUrl,
                    track.Provider,
                    row.UserId,
                    requester?.DisplayName ?? row.UserId,
                    row.CreatedAt,
                    requester?.Color
                )
                {
                    RequesterPlatform = row.Provider,
                }
            );
        }

        return Result.Success(items);
    }

    public async Task<Result<List<TopRequesterDto>>> GetTopRequestersAsync(
        Guid broadcasterId,
        int limit,
        CancellationToken cancellationToken = default
    )
    {
        var counts = await db
            .Records.AsNoTracking()
            .Where(r =>
                r.BroadcasterId == broadcasterId && r.RecordType == SongRequestHistory.RecordType
            )
            .GroupBy(r => new { r.Provider, r.UserId })
            .Select(g => new
            {
                g.Key.Provider,
                g.Key.UserId,
                Count = g.Count(),
            })
            .OrderByDescending(g => g.Count)
            .ThenBy(g => g.UserId)
            .ThenBy(g => g.Provider)
            .ToListAsync(cancellationToken);
        HiddenPeople hidden = await db.HiddenFromBoardsAsync(broadcasterId, cancellationToken);
        counts = [.. counts.Where(c => !hidden.HasAccount(c.Provider, c.UserId)).Take(limit)];

        Dictionary<(string Platform, string Id), User> people = await db.HoldersOfAccountsAsync(
            db.Users.AsNoTracking(),
            counts.Select(c => (c.Provider, c.UserId)),
            cancellationToken
        );

        List<TopRequesterDto> top = [];
        foreach (var count in counts)
        {
            User? requester = people.GetValueOrDefault((count.Provider, count.UserId));
            top.Add(
                new(
                    count.UserId,
                    requester?.DisplayName ?? count.UserId,
                    count.Count,
                    requester?.Color
                )
                {
                    Platform = count.Provider,
                }
            );
        }

        return Result.Success(top);
    }

    public async Task<IReadOnlyDictionary<string, RequesterIdentityDto>> QueuedRequestersAsync(
        Guid broadcasterId,
        IReadOnlyCollection<string> requestIds,
        CancellationToken cancellationToken = default
    )
    {
        Dictionary<string, RequesterIdentityDto> found = new(StringComparer.Ordinal);
        if (requestIds.Count == 0)
            return found;

        var rows = await db
            .Records.AsNoTracking()
            .Where(r =>
                r.BroadcasterId == broadcasterId
                && r.RecordType == SongRequestHistory.PendingRecordType
            )
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.Id)
            .Select(r => new
            {
                r.Provider,
                r.UserId,
                r.Data,
            })
            .ToListAsync(cancellationToken);

        Dictionary<(string Platform, string Id), User> people = await db.HoldersOfAccountsAsync(
            db.Users.AsNoTracking(),
            rows.Select(r => (r.Provider, r.UserId)),
            cancellationToken
        );

        foreach (var row in rows)
        {
            string? requestId = Deserialize(row.Data)?.SourceRef;
            if (requestId is null || !requestIds.Contains(requestId))
                continue;

            User? requester = people.GetValueOrDefault((row.Provider, row.UserId));
            found.TryAdd(
                requestId,
                new RequesterIdentityDto(row.UserId, requester?.Color) { Platform = row.Provider }
            );
        }

        return found;
    }

    public async Task<RequesterIdentityDto?> PlayingRequesterAsync(
        Guid broadcasterId,
        string trackUri,
        string requestedBy,
        CancellationToken cancellationToken = default
    )
    {
        List<(string Platform, string Id)> requests = await RequestsOfTrackAsync(
            broadcasterId,
            trackUri,
            DateTime.MinValue,
            cancellationToken
        );
        Dictionary<(string Platform, string Id), User> people = await db.HoldersOfAccountsAsync(
            db.Users.AsNoTracking(),
            requests,
            cancellationToken
        );

        // The newest request for this song can be a later one by somebody else, so the name decides.
        foreach ((string Platform, string Id) request in requests)
        {
            User? requester = people.GetValueOrDefault(request);
            if (requester is null)
                continue;

            if (
                string.Equals(
                    requester.DisplayName,
                    requestedBy,
                    StringComparison.OrdinalIgnoreCase
                )
                || string.Equals(
                    requester.Username,
                    requestedBy,
                    StringComparison.OrdinalIgnoreCase
                )
            )
                return new RequesterIdentityDto(request.Id, requester.Color)
                {
                    Platform = request.Platform,
                };
        }

        return null;
    }

    public async Task<Dictionary<string, RequesterIdentityDto>> ResolveRequestersAsync(
        IReadOnlyCollection<string> displayNames,
        CancellationToken cancellationToken = default
    )
    {
        List<string> wanted = displayNames.Select(n => n.ToLowerInvariant()).Distinct().ToList();
        List<User> users = await db
            .Users.AsNoTracking()
            .Where(u => u.TwitchUserId != null && wanted.Contains(u.UsernameNormalized))
            .ToListAsync(cancellationToken);

        Dictionary<string, RequesterIdentityDto> found = new(StringComparer.OrdinalIgnoreCase);
        foreach (string name in displayNames)
        {
            User? match = users.FirstOrDefault(u =>
                string.Equals(u.UsernameNormalized, name, StringComparison.OrdinalIgnoreCase)
            );
            if (match is not null)
                found[name] = new RequesterIdentityDto(match.TwitchUserId!, match.Color);
        }

        return found;
    }

    public async Task<StoredSongRequester?> LastRequesterOfAsync(
        Guid broadcasterId,
        string trackUri,
        DateTime since,
        CancellationToken cancellationToken = default
    )
    {
        List<(string Platform, string Id)> requests = await RequestsOfTrackAsync(
            broadcasterId,
            trackUri,
            since,
            cancellationToken
        );
        if (requests.Count == 0)
            return null;

        (string platform, string id) = requests[0];
        Dictionary<string, User> people = await db.HoldersOnPlatformAsync(
            db.Users.AsNoTracking(),
            platform,
            [id],
            cancellationToken
        );
        User? person = people.GetValueOrDefault(id);
        return new(person?.DisplayName ?? id, person?.Id, platform);
    }

    /// <summary>Who requested this track since <paramref name="since"/>, newest request first.</summary>
    private async Task<List<(string Platform, string Id)>> RequestsOfTrackAsync(
        Guid broadcasterId,
        string trackUri,
        DateTime since,
        CancellationToken cancellationToken
    )
    {
        var candidates = await db
            .Records.AsNoTracking()
            .Where(r =>
                r.BroadcasterId == broadcasterId
                && (
                    r.RecordType == SongRequestHistory.RecordType
                    || r.RecordType == SongRequestHistory.PendingRecordType
                )
                && r.CreatedAt >= since
                && r.Data.Contains(trackUri)
            )
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.Id)
            .Take(5)
            .Select(r => new
            {
                r.Provider,
                r.UserId,
                r.Data,
            })
            .ToListAsync(cancellationToken);

        // Contains is a coarse filter: "track:a" also matches "track:ab", so the exact uri decides.
        return
        [
            .. candidates
                .Where(c => Deserialize(c.Data)?.TrackUri == trackUri)
                .Select(c => (c.Provider, c.UserId)),
        ];
    }

    private static SongRequestHistory? Deserialize(string data)
    {
        try
        {
            return JsonSerializer.Deserialize<SongRequestHistory>(data, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
