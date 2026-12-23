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

namespace NomNomzBot.Api.Hubs;

/// <summary>
/// The uncached read behind <see cref="IHubUserEnricher"/>: one <c>Users</c> lookup by <c>TwitchUserId</c>
/// (with the pronoun pair included so the display string can be formatted) plus one optional
/// <c>ChannelCommunityStandings</c> lookup for this broadcaster/viewer pair. Returns <c>null</c> only when the
/// viewer has no internal <c>User</c> row at all (never seen by this bot instance yet) — every other field is
/// independently nullable on the returned <see cref="HubUserEnrichment"/>.
/// </summary>
public sealed class HubUserEnrichmentStore(IApplicationDbContext db) : IHubUserEnrichmentStore
{
    public async Task<HubUserEnrichment?> LoadAsync(
        Guid broadcasterId,
        string twitchUserId,
        CancellationToken ct = default
    )
    {
        IReadOnlyDictionary<string, HubUserEnrichment> loaded = await LoadManyAsync(
            broadcasterId,
            [twitchUserId],
            ct
        );
        return loaded.GetValueOrDefault(twitchUserId);
    }

    public async Task<IReadOnlyDictionary<string, HubUserEnrichment>> LoadManyAsync(
        Guid broadcasterId,
        IReadOnlyList<string> twitchUserIds,
        CancellationToken ct = default
    )
    {
        List<User> users = await db
            .Users.Include(user => user.Pronoun)
            .Include(user => user.AltPronoun)
            .Where(user => twitchUserIds.Contains(user.TwitchUserId))
            .ToListAsync(ct);

        List<Guid> userIds = [.. users.Select(user => user.Id)];
        // A viewer with no standing row in this channel stays absent here, which is not the same as the explicit
        // CommunityStanding.Everyone value (a real, recorded row at the floor of the ladder).
        Dictionary<Guid, CommunityStanding> standings = await db
            .ChannelCommunityStandings.Where(row =>
                row.BroadcasterId == broadcasterId && userIds.Contains(row.UserId)
            )
            .ToDictionaryAsync(row => row.UserId, row => row.Standing, ct);

        Dictionary<string, HubUserEnrichment> loaded = new(StringComparer.Ordinal);
        foreach (User user in users)
        {
            if (user.TwitchUserId is not { } twitchUserId)
                continue;

            string? standingName = standings.TryGetValue(
                user.Id,
                out CommunityStanding standing
            ) switch
            {
                true => standing.ToString(),
                false => null,
            };
            loaded[twitchUserId] = new(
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
