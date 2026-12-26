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
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Rewards.Entities;
using NomNomzBot.Infrastructure.Identity;
using Record = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Dashboard.Stats;

/// <summary>
/// The people banned in one channel when the recap is built. Platform accounts (the chat, redemption, song request
/// and channel-fact rows carry these) and local user ids (the command usage rows carry these) are both kept, so
/// each metric can ask in the key its own rows use.
/// </summary>
public sealed record BannedPeople(
    HashSet<(string Platform, string Id)> Accounts,
    HashSet<Guid> UserIds
)
{
    public static readonly BannedPeople None = new([], []);

    public bool HasAccount(string platform, string? id) =>
        id is not null && Accounts.Contains((platform, id));

    public ILookup<string, string> IdsByPlatform() =>
        Accounts.ToLookup(account => account.Platform, account => account.Id);
}

/// <summary>
/// The one place the recap decides who is banned. A person is banned when the newest ban or unban in the moderation
/// ledger is a ban, or when the channel's ban list holds them and the ledger has no unban for them. A timeout is
/// not a ban, and a person who was unbanned counts again. Read once per request and shared by every metric.
/// </summary>
public sealed class StreamBanFilter(IApplicationDbContext db)
{
    private Guid? _channelId;
    private BannedPeople? _banned;

    public async Task<BannedPeople> ForChannelAsync(Guid channelId, CancellationToken ct)
    {
        if (_channelId == channelId && _banned is not null)
            return _banned;

        _banned = await LoadAsync(channelId, ct);
        _channelId = channelId;
        return _banned;
    }

    private async Task<BannedPeople> LoadAsync(Guid channelId, CancellationToken ct)
    {
        List<string> banKinds =
        [
            ModerationHistoryEntryKinds.Ban,
            ModerationHistoryEntryKinds.Unban,
        ];
        var ledger = await db
            .ModerationHistoryEntries.AsNoTracking()
            .Where(e => e.BroadcasterId == channelId && banKinds.Contains(e.ActionType))
            .Select(e => new
            {
                e.SubjectTwitchUserId,
                e.SubjectUserId,
                e.Provider,
                e.ActionType,
                e.OccurredAt,
            })
            .ToListAsync(ct);

        Dictionary<(Guid UserId, string Id), string> otherPlatforms = await OtherPlatformsAsync(
            [.. ledger.Select(e => e.SubjectUserId).Distinct()],
            ct
        );
        (string Platform, string Id) AccountOf(string? provider, Guid userId, string id) =>
            (
                provider
                    ?? otherPlatforms.GetValueOrDefault((userId, id), AuthEnums.Platform.Twitch),
                id
            );

        Dictionary<(string Platform, string Id), bool> newestIsBan = ledger
            .GroupBy(e => AccountOf(e.Provider, e.SubjectUserId, e.SubjectTwitchUserId))
            .ToDictionary(
                g => g.Key,
                g =>
                    g.OrderByDescending(e => e.OccurredAt).First().ActionType
                    == ModerationHistoryEntryKinds.Ban
            );

        List<string> listed = await db
            .Configurations.AsNoTracking()
            .Where(c => c.BroadcasterId == channelId && c.Key.StartsWith("ban:"))
            .Select(c => c.Key.Substring(4))
            .ToListAsync(ct);

        HashSet<(string Platform, string Id)> accounts = newestIsBan
            .Where(p => p.Value)
            .Select(p => p.Key)
            .ToHashSet();
        // The channel's ban list is read from Twitch, so its ids are Twitch ids.
        accounts.UnionWith(
            listed
                .Select(id => (AuthEnums.Platform.Twitch, id))
                .Where(account => !newestIsBan.ContainsKey(account))
        );

        if (accounts.Count == 0)
            return BannedPeople.None;

        Dictionary<(string Platform, string Id), User> known = await db.HoldersOfAccountsAsync(
            db.Users.AsNoTracking(),
            accounts,
            ct
        );
        HashSet<Guid> userIds = known.Values.Select(user => user.Id).ToHashSet();
        foreach (
            var entry in ledger.Where(e =>
                accounts.Contains(AccountOf(e.Provider, e.SubjectUserId, e.SubjectTwitchUserId))
            )
        )
            userIds.Add(entry.SubjectUserId);

        return new BannedPeople(accounts, userIds);
    }

    /// <summary>
    /// The accounts these people hold outside Twitch. An old ledger row can lack its platform; then the
    /// person's own accounts say which platform the id belongs to.
    /// </summary>
    private async Task<Dictionary<(Guid UserId, string Id), string>> OtherPlatformsAsync(
        List<Guid> userIds,
        CancellationToken ct
    )
    {
        List<UserIdentity> identities = await db
            .UserIdentities.AsNoTracking()
            .Where(identity =>
                userIds.Contains(identity.UserId) && identity.Provider != AuthEnums.Platform.Twitch
            )
            .ToListAsync(ct);
        return identities
            .DistinctBy(identity => (identity.UserId, identity.ProviderUserId))
            .ToDictionary(
                identity => (identity.UserId, identity.ProviderUserId),
                identity => identity.Provider
            );
    }
}

/// <summary>Leaves banned people out of the rows a recap metric counts.</summary>
public static class StreamBanQueries
{
    public static IQueryable<ChatMessage> WithoutBanned(
        this IQueryable<ChatMessage> rows,
        BannedPeople banned
    )
    {
        foreach (IGrouping<string, string> onPlatform in banned.IdsByPlatform())
        {
            string platform = onPlatform.Key;
            List<string> ids = [.. onPlatform];
            rows = rows.Where(m => m.Provider != platform || !ids.Contains(m.UserId));
        }

        return rows;
    }

    /// <summary>Only Twitch has channel-point rewards, so a redemption's viewer id is a Twitch id.</summary>
    public static IQueryable<Redemption> WithoutBanned(
        this IQueryable<Redemption> rows,
        BannedPeople banned
    )
    {
        List<string> ids = [.. banned.IdsByPlatform()[AuthEnums.Platform.Twitch]];
        return rows.Where(r => !ids.Contains(r.UserId));
    }

    public static IQueryable<Record> WithoutBanned(
        this IQueryable<Record> rows,
        BannedPeople banned
    )
    {
        foreach (IGrouping<string, string> onPlatform in banned.IdsByPlatform())
        {
            string platform = onPlatform.Key;
            List<string> ids = [.. onPlatform];
            rows = rows.Where(r => r.Provider != platform || !ids.Contains(r.UserId));
        }

        return rows;
    }

    public static IQueryable<CommandUsage> WithoutBanned(
        this IQueryable<CommandUsage> rows,
        BannedPeople banned
    )
    {
        List<Guid> ids = banned.UserIds.ToList();
        return rows.Where(u => !ids.Contains(u.ViewerUserId));
    }
}
