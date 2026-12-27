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
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The one place that knows what a privacy opt-out covers. "Every channel" is one marker on the person, so it
/// holds for profiles made later; "this channel" is the channel's leaderboard opt-out row, held by privacy.
/// </summary>
public static class PrivacyOptOuts
{
    /// <summary>Whether a privacy opt-out covers this person in this channel.</summary>
    public static async Task<bool> CoversAsync(
        this IApplicationDbContext db,
        Guid broadcasterId,
        Guid userId,
        CancellationToken ct = default
    ) =>
        await db.Users.AnyAsync(user => user.Id == userId && user.PrivacyOptOutEverywhere, ct)
        || await db.HeldInChannelAsync(broadcasterId, userId, ct);

    /// <summary>Whether the person opted out for this channel itself, whatever they chose for every channel.</summary>
    public static Task<bool> HeldInChannelAsync(
        this IApplicationDbContext db,
        Guid broadcasterId,
        Guid userId,
        CancellationToken ct = default
    ) =>
        db
            .LeaderboardOptOuts.IgnoreQueryFilters()
            .AnyAsync(
                row =>
                    row.BroadcasterId == broadcasterId
                    && row.ViewerUserId == userId
                    && row.DeletedAt == null
                    && row.HeldByPrivacy,
                ct
            );

    /// <summary>Everyone this channel's boards leave out: its opt-out rows and every-channel opt-outs.</summary>
    public static async Task<HiddenPeople> HiddenFromBoardsAsync(
        this IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        List<Guid> inChannel = await db
            .LeaderboardOptOuts.IgnoreQueryFilters()
            .Where(row => row.BroadcasterId == broadcasterId && row.DeletedAt == null)
            .Select(row => row.ViewerUserId)
            .ToListAsync(ct);
        List<User> people = await db
            .Users.AsNoTracking()
            .Where(user => user.PrivacyOptOutEverywhere || inChannel.Contains(user.Id))
            .ToListAsync(ct);

        HashSet<Guid> userIds = [.. inChannel, .. people.Select(user => user.Id)];
        List<UserIdentity> identities = await db
            .UserIdentities.AsNoTracking()
            .Where(identity => userIds.Contains(identity.UserId))
            .ToListAsync(ct);
        HashSet<(string Platform, string Id)> accounts =
        [
            .. identities.Select(identity => (identity.Provider, identity.ProviderUserId)),
            .. people
                .Where(user => user.TwitchUserId is not null)
                .Select(user => (AuthEnums.Platform.Twitch, user.TwitchUserId!)),
        ];
        return new(userIds, accounts);
    }

    /// <summary>
    /// Everyone the overlays leave out. One set of overlays shows every linked chat, so an opt-out made in any of
    /// them counts.
    /// </summary>
    public static async Task<HiddenPeople> HiddenFromOverlaysAsync(
        this IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        List<Guid> chats = await ConfigOwner.ChannelsOnStreamAsync(db, broadcasterId, ct);
        return await db.HiddenFromBoardsAsync(chats, ct);
    }

    /// <summary>Everyone the boards over several channels leave out: an opt-out in any of them counts.</summary>
    public static async Task<HiddenPeople> HiddenFromBoardsAsync(
        this IApplicationDbContext db,
        IReadOnlyList<Guid> channelIds,
        CancellationToken ct = default
    )
    {
        HashSet<Guid> userIds = [];
        HashSet<(string Platform, string Id)> accounts = [];
        foreach (Guid channelId in channelIds)
        {
            HiddenPeople hidden = await db.HiddenFromBoardsAsync(channelId, ct);
            userIds.UnionWith(hidden.UserIds);
            accounts.UnionWith(hidden.Accounts);
        }

        return new(userIds, accounts);
    }

    /// <summary>Records the choice; a null channel means every channel. The caller saves.</summary>
    public static async Task MarkAsync(
        this IApplicationDbContext db,
        User person,
        Guid? broadcasterId,
        DateTime now,
        CancellationToken ct = default
    )
    {
        if (broadcasterId is not { } channelId)
        {
            person.PrivacyOptOutEverywhere = true;
            return;
        }

        LeaderboardOptOut? row = await db
            .LeaderboardOptOuts.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                optOut => optOut.BroadcasterId == channelId && optOut.ViewerUserId == person.Id,
                ct
            );
        if (row is null)
        {
            row = new()
            {
                BroadcasterId = channelId,
                ViewerUserId = person.Id,
                ViewerTwitchUserId = string.Empty,
                OptedOutAt = now,
                WithoutOwnChoice = true,
            };
            db.LeaderboardOptOuts.Add(row);
        }
        else if (row.DeletedAt is not null)
        {
            row.DeletedAt = null;
            row.OptedOutAt = now;
            row.WithoutOwnChoice = true;
        }

        row.HeldByPrivacy = true;
    }

    /// <summary>Undoes exactly what <see cref="MarkAsync"/> and the profile flags set, in the same reach.</summary>
    public static async Task<int> LiftAsync(
        this IApplicationDbContext db,
        User person,
        Guid? broadcasterId,
        DateTime now,
        CancellationToken ct = default
    )
    {
        if (broadcasterId is null)
            person.PrivacyOptOutEverywhere = false;
        else
        {
            LeaderboardOptOut? row = await db
                .LeaderboardOptOuts.IgnoreQueryFilters()
                .FirstOrDefaultAsync(
                    optOut =>
                        optOut.BroadcasterId == broadcasterId
                        && optOut.ViewerUserId == person.Id
                        && optOut.DeletedAt == null
                        && optOut.HeldByPrivacy,
                    ct
                );
            if (row is not null)
            {
                row.HeldByPrivacy = false;
                if (row.WithoutOwnChoice)
                    row.DeletedAt = now;
            }
        }

        await db.SaveChangesAsync(ct);

        List<ViewerProfile> profiles = await db
            .ViewerProfiles.IgnoreQueryFilters()
            .Where(profile =>
                profile.ViewerUserId == person.Id
                && profile.DeletedAt == null
                && profile.AnalyticsOptOutFromPrivacy
                && (broadcasterId == null || profile.BroadcasterId == broadcasterId)
            )
            .ToListAsync(ct);
        int lifted = 0;
        foreach (ViewerProfile profile in profiles)
        {
            if (await db.CoversAsync(profile.BroadcasterId, person.Id, ct))
                continue;
            profile.IsAnalyticsOptedOut = false;
            profile.AnalyticsOptOutFromPrivacy = false;
            lifted++;
        }

        return lifted;
    }
}
