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
using NomNomzBot.Application.Tts.Dtos;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Tts;

/// <summary>
/// The spoken history over <see cref="TtsUsageRecord"/>: newest first, keyed by the row id, so a
/// <c>before</c> cursor walks to older rows with no overlap even when two rows share a timestamp.
/// </summary>
public class TtsHistoryService(IApplicationDbContext db) : ITtsHistoryService
{
    private const int MaxLimit = 100;

    public async Task<Result<TtsHistoryPageDto>> ListAsync(
        Guid broadcasterId,
        int limit,
        int? before,
        CancellationToken cancellationToken = default
    )
    {
        int take = Math.Clamp(limit, 1, MaxLimit);

        IQueryable<TtsUsageRecord> query = db.TtsUsageRecords.Where(r =>
            r.BroadcasterId == broadcasterId && !r.Failed
        );
        if (before is not null)
            query = query.Where(r => r.Id < before);

        // One extra row tells whether an older page exists.
        List<TtsUsageRecord> rows = await query
            .OrderByDescending(r => r.Id)
            .Take(take + 1)
            .ToListAsync(cancellationToken);

        bool hasMore = rows.Count > take;
        Dictionary<TtsRequester, User> requesters = await RequestersAsync(
            rows.Take(take).Select(RequesterOf).Distinct(),
            cancellationToken
        );

        List<TtsHistoryEntryDto> items =
        [
            .. rows.Take(take)
                .Select(r =>
                {
                    requesters.TryGetValue(RequesterOf(r), out User? requester);
                    return new TtsHistoryEntryDto(
                        r.Id,
                        r.Text,
                        r.VoiceId,
                        r.Provider,
                        r.UserId,
                        r.OccurredAt,
                        requester?.DisplayName,
                        requester?.Color,
                        r.RequesterPlatform
                    );
                }),
        ];

        return Result.Success(new TtsHistoryPageDto(items, hasMore ? items[^1].Id : null));
    }

    private static TtsRequester RequesterOf(TtsUsageRecord row) =>
        new(row.UserId, row.RequesterPlatform);

    private async Task<Dictionary<TtsRequester, User>> RequestersAsync(
        IEnumerable<TtsRequester> requesters,
        CancellationToken ct
    )
    {
        Dictionary<TtsRequester, User> people = [];
        foreach (
            IGrouping<string, string> onPlatform in requesters.GroupBy(
                requester => requester.Platform,
                requester => requester.UserId
            )
        )
        {
            Dictionary<string, User> holders = await db.HoldersOnPlatformAsync(
                db.Users,
                onPlatform.Key,
                [.. onPlatform],
                ct
            );
            foreach ((string userId, User person) in holders)
                people[new(userId, onPlatform.Key)] = person;
        }
        return people;
    }
}
