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
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Api.Hubs;

/// <summary>
/// The uncached read behind <see cref="IHubUserEnricher"/>: one <c>Users</c> lookup by platform and id
/// (with the pronoun pair included so the display string can be formatted) plus one optional
/// <c>ChannelCommunityStandings</c> lookup for this broadcaster/viewer pair. Returns <c>null</c> only when the
/// viewer has no internal <c>User</c> row at all (never seen by this bot instance yet) — every other field is
/// independently nullable on the returned <see cref="HubUserEnrichment"/>.
/// </summary>
public sealed class HubUserEnrichmentStore(IApplicationDbContext db) : IHubUserEnrichmentStore
{
    public async Task<HubUserEnrichment?> LoadAsync(
        Guid broadcasterId,
        string platform,
        string platformUserId,
        CancellationToken ct = default
    )
    {
        IReadOnlyDictionary<string, HubUserEnrichment> loaded = await LoadManyAsync(
            broadcasterId,
            platform,
            [platformUserId],
            ct
        );
        return loaded.GetValueOrDefault(platformUserId);
    }

    public async Task<IReadOnlyDictionary<string, HubUserEnrichment>> LoadManyAsync(
        Guid broadcasterId,
        string platform,
        IReadOnlyList<string> platformUserIds,
        CancellationToken ct = default
    )
    {
        Dictionary<string, User> users = await db.HoldersOnPlatformAsync(
            db.Users.Include(user => user.Pronoun).Include(user => user.AltPronoun),
            platform,
            platformUserIds,
            ct
        );

        List<Guid> userIds = [.. users.Values.Select(user => user.Id)];
        // A viewer with no standing row in this channel stays absent here, which is not the same as the explicit
        // CommunityStanding.Everyone value (a real, recorded row at the floor of the ladder).
        Dictionary<Guid, CommunityStanding> standings = await db
            .ChannelCommunityStandings.Where(row =>
                row.BroadcasterId == broadcasterId && userIds.Contains(row.UserId)
            )
            .ToDictionaryAsync(row => row.UserId, row => row.Standing, ct);

        Dictionary<string, HubUserEnrichment> loaded = new(StringComparer.Ordinal);
        foreach ((string platformUserId, User user) in users)
        {
            string? standingName = standings.TryGetValue(
                user.Id,
                out CommunityStanding standing
            ) switch
            {
                true => standing.ToString(),
                false => null,
            };
            loaded[platformUserId] = new(
                user.DisplayName,
                user.ProfileImageUrl,
                UserPronounDisplay.Format(user.Pronoun, user.AltPronoun),
                standingName,
                user.Color
            );
        }

        return loaded;
    }
}
