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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Pipeline;
using NomNomzBot.Domain.Analytics.Entities;

namespace NomNomzBot.Infrastructure.Identity.Pipeline;

/// <summary>
/// Supplies the channel's known viewers for the <c>twitch_user</c> resource-picker kind (S-RICH-PICKERS),
/// sourced from the per-channel <see cref="ViewerProfile"/> aggregate (schema M.1) — everyone who has actually
/// been seen in this channel, not a channel-wide Twitch search (Helix has none). <see cref="PipelineOption.Value"/>
/// is the Twitch user id, matching what every <c>user_id</c> field (ban/shoutout/…) actually stores.
/// <see cref="PipelineOption.SecondaryText"/> is the login (<c>@username</c>), which frequently differs from the
/// display name. This source can grow large, so results are paginated and searchable.
/// </summary>
internal sealed class TwitchUserOptionProvider : IPipelineOptionProvider
{
    private readonly IApplicationDbContext _db;

    public TwitchUserOptionProvider(IApplicationDbContext db)
    {
        _db = db;
    }

    public PipelineActionFieldKind Kind => PipelineActionFieldKind.TwitchUser;

    public async Task<Result<PipelineOptionListResult>> GetOptionsAsync(
        Guid broadcasterId,
        PipelineOptionQuery request,
        CancellationToken ct = default
    )
    {
        // The profile's id column also holds Kick and YouTube ids; this picker hands out Twitch ids only.
        IQueryable<ViewerProfile> query = _db.ViewerProfiles.Where(p =>
            p.BroadcasterId == broadcasterId
            && _db.Users.Any(u => u.Id == p.ViewerUserId && u.TwitchUserId == p.ViewerTwitchUserId)
        );
        if (request.IsValueLookup)
            query = query.Where(p => p.ViewerTwitchUserId == request.Value);
        else if (!string.IsNullOrWhiteSpace(request.Search))
        {
            string term = request.Search.ToLowerInvariant();
            query = query.Where(p =>
                (p.DisplayNameSnapshot != null && p.DisplayNameSnapshot.ToLower().Contains(term))
                || (p.UsernameSnapshot != null && p.UsernameSnapshot.ToLower().Contains(term))
            );
        }

        int total = await query.CountAsync(ct);
        List<ViewerProfile> page = await query
            .OrderByDescending(p => p.LastSeenAt)
            .Skip((request.Pagination.Page - 1) * request.Pagination.PageSize)
            .Take(request.Pagination.PageSize)
            .ToListAsync(ct);

        Dictionary<Guid, string?> avatarsByUserId = await _db
            .Users.Where(u => page.Select(p => p.ViewerUserId).Contains(u.Id))
            .Select(u => new { u.Id, u.ProfileImageUrl })
            .ToDictionaryAsync(u => u.Id, u => u.ProfileImageUrl, ct);

        List<PipelineOption> options =
        [
            .. page.Select(p => ToOption(p, avatarsByUserId.GetValueOrDefault(p.ViewerUserId))),
        ];
        return Result.Success(PipelineOptionListResult.Of(options, total));
    }

    private static PipelineOption ToOption(ViewerProfile profile, string? avatarUrl)
    {
        string label =
            profile.DisplayNameSnapshot ?? profile.UsernameSnapshot ?? profile.ViewerTwitchUserId;
        string? secondaryText = (profile.UsernameSnapshot is null) switch
        {
            true => null,
            false => $"@{profile.UsernameSnapshot}",
        };

        return new PipelineOption(
            profile.ViewerTwitchUserId,
            label,
            secondaryText,
            avatarUrl,
            PipelineOptionState.Selectable
        );
    }
}
