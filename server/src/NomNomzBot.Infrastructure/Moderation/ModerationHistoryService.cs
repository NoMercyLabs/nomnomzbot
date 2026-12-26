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
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// The read + manual-note implementation of <see cref="IModerationHistoryService"/>: reads the queryable
/// <see cref="ModerationHistoryEntry"/> log; a manual note is written through the one surviving note store
/// (<see cref="IModerationService.AddUserNoteAsync"/>), never as a history row.
/// </summary>
public sealed class ModerationHistoryService(
    IApplicationDbContext db,
    IModerationService moderation
) : IModerationHistoryService
{
    public async Task<Result<PagedList<ModerationHistoryEntryDto>>> GetHistoryAsync(
        Guid broadcasterId,
        ModerationHistoryQuery query,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        IQueryable<ModerationHistoryEntry> filtered = db.ModerationHistoryEntries.Where(e =>
            e.BroadcasterId == broadcasterId
        );

        if (query.SubjectUserId is { } subjectUserId)
            filtered = filtered.Where(e => e.SubjectUserId == subjectUserId);

        if (query.FromUtc is { } from)
            filtered = filtered.Where(e => e.OccurredAt >= from);

        if (query.ToUtc is { } to)
            filtered = filtered.Where(e => e.OccurredAt <= to);

        if (!string.IsNullOrWhiteSpace(query.ActionType))
            filtered = filtered.Where(e => e.ActionType == query.ActionType);

        int total = await filtered.CountAsync(ct);

        List<ModerationHistoryEntryDto> items = await filtered
            .OrderByDescending(e => e.OccurredAt)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .Select(e => new ModerationHistoryEntryDto(
                e.Id,
                e.SubjectUserId,
                e.SubjectTwitchUserId,
                e.ActionType,
                e.ModeratorUserId,
                e.ModeratorDisplayName,
                e.Reason,
                e.DurationSeconds,
                e.OccurredAt,
                e.AcknowledgedAt
            ))
            .ToListAsync(ct);

        return Result.Success(
            new PagedList<ModerationHistoryEntryDto>(
                items,
                pagination.Page,
                pagination.PageSize,
                total
            )
        );
    }

    public async Task<Result<UserNoteDto>> AddNoteAsync(
        Guid broadcasterId,
        Guid subjectUserId,
        Guid moderatorUserId,
        string note,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(note))
            return Errors.ValidationFailed("A moderation note needs text.").ToTyped<UserNoteDto>();

        User? subject = await db.Users.FirstOrDefaultAsync(u => u.Id == subjectUserId, ct);
        if (subject?.TwitchUserId is null)
            return Errors.NotFound<UserNoteDto>("User", subjectUserId.ToString());

        return await moderation.AddUserNoteAsync(
            broadcasterId.ToString(),
            subject.TwitchUserId,
            new CreateUserNoteRequest { Content = note },
            moderatorUserId.ToString(),
            AuthEnums.Platform.Twitch,
            ct
        );
    }
}
