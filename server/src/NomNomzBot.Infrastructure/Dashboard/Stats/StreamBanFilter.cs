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
using NomNomzBot.Application.Community;
using NomNomzBot.Application.Dashboard.Stats;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Domain.Rewards.Entities;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Moderation;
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

/// <summary>One ban of a person; <c>UnbannedAt</c> is null when nobody lifted it.</summary>
public sealed record PastBan(
    string Id,
    string BannedBy,
    string? Reason,
    DateTime BannedAt,
    DateTime? UnbannedAt
);

/// <summary>
/// The one place that decides who is banned, for the recap and the people pages. The newest ban or unban counts,
/// from the moderation ledger and from the unbans made on the dashboard. The channel's ban list adds a person the
/// ledger does not know, or a ban it dates after the last unban. A timeout is not a ban. Read once per request.
/// </summary>
public sealed class StreamBanFilter(IApplicationDbContext db)
{
    private Guid? _channelId;
    private BannedPeople _banned = BannedPeople.None;
    private StreamWindow? _window;
    private BannedPeople _bannedOnStream = BannedPeople.None;
    private ILookup<(string Platform, string Id), Act> _acts = NoActs;
    private Dictionary<(string Platform, string Id), ListedBan> _listed = [];

    private static readonly ILookup<(string Platform, string Id), Act> NoActs = Array
        .Empty<Act>()
        .ToLookup(act => act.Account);

    public async Task<BannedPeople> ForChannelAsync(Guid channelId, CancellationToken ct)
    {
        if (_channelId == channelId)
            return _banned;

        _banned = await LoadAsync(channelId, ct);
        _channelId = channelId;
        return _banned;
    }

    /// <summary>The people banned in any channel of the stream, each by the account that was banned.</summary>
    public async Task<BannedPeople> ForStreamAsync(StreamWindow window, CancellationToken ct)
    {
        if (ReferenceEquals(_window, window))
            return _bannedOnStream;

        HashSet<(string Platform, string Id)> accounts = [];
        HashSet<Guid> userIds = [];
        foreach (Guid channelId in window.ChannelIds)
        {
            BannedPeople banned = await ForChannelAsync(channelId, ct);
            accounts.UnionWith(banned.Accounts);
            userIds.UnionWith(banned.UserIds);
        }

        _bannedOnStream = new(accounts, userIds);
        _window = window;
        return _bannedOnStream;
    }

    /// <summary>Every ban of one person in the channel, newest first, each with the moment it was lifted.</summary>
    public async Task<IReadOnlyList<PastBan>> HistoryAsync(
        Guid channelId,
        string platform,
        string platformUserId,
        CancellationToken ct
    )
    {
        (string Platform, string Id) account = (platform, platformUserId);
        BannedPeople banned = await ForChannelAsync(channelId, ct);
        List<Act> acts = [.. _acts[account].OrderBy(act => act.At)];
        List<ModerationHistoryEntry> entries =
        [
            .. acts.Where(act => act.IsBan)
                .Select(act => act.Entry)
                .OfType<ModerationHistoryEntry>(),
        ];
        List<Guid?> moderatorIds = [.. entries.Select(entry => entry.ModeratorUserId).Distinct()];
        Dictionary<Guid, string> moderatorNames = await db
            .Users.AsNoTracking()
            .Where(user => moderatorIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.DisplayName, ct);

        List<PastBan> bans =
        [
            .. entries.Select(entry => new PastBan(
                entry.Id.ToString(),
                entry.ModeratorDisplayName
                    ?? moderatorNames.GetValueOrDefault(entry.ModeratorUserId ?? Guid.Empty, ""),
                entry.Reason,
                entry.OccurredAt,
                acts.FirstOrDefault(act => !act.IsBan && act.At >= entry.OccurredAt)?.At
            )),
        ];
        // The list only adds a ban the ledger missed.
        if (
            banned.HasAccount(platform, platformUserId)
            && Newest(account) is not { IsBan: true }
            && _listed.TryGetValue(account, out ListedBan? listed)
        )
            bans.Add(
                new(
                    listed.Key,
                    listed.Ban?.BannedBy ?? "",
                    listed.Ban?.Reason,
                    listed.Ban?.BannedAt ?? listed.CreatedAt,
                    UnbannedAt: null
                )
            );

        return [.. bans.OrderByDescending(ban => ban.BannedAt)];
    }

    private sealed record Act(
        (string Platform, string Id) Account,
        bool IsBan,
        DateTime At,
        ModerationHistoryEntry? Entry
    );

    private sealed record ListedBan(string Key, DateTime CreatedAt, BanEntry? Ban);

    // At the same moment the unban counts: nobody is unbanned before the ban.
    private Act? Newest((string Platform, string Id) account) =>
        _acts[account].OrderByDescending(act => act.At).ThenBy(act => act.IsBan).FirstOrDefault();

    private bool IsBanned((string Platform, string Id) account)
    {
        Act? newest = Newest(account);
        if (newest is { IsBan: true })
            return true;
        if (!_listed.TryGetValue(account, out ListedBan? listed))
            return false;

        return newest is null || listed.Ban?.BannedAt > newest.At;
    }

    private async Task<BannedPeople> LoadAsync(Guid channelId, CancellationToken ct)
    {
        List<string> banKinds =
        [
            ModerationHistoryEntryKinds.Ban,
            ModerationHistoryEntryKinds.Unban,
        ];
        // The tenant filter would hide the bans of the streamer's other platforms.
        List<ModerationHistoryEntry> ledger = await db
            .ModerationHistoryEntries.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(e => e.BroadcasterId == channelId && banKinds.Contains(e.ActionType))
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

        List<DashboardUnban> unbans = await DashboardUnbans.ReadAsync(db, channelId, ct);
        _acts = ledger
            .Select(e => new Act(
                AccountOf(e.Provider, e.SubjectUserId, e.SubjectTwitchUserId),
                e.ActionType == ModerationHistoryEntryKinds.Ban,
                e.OccurredAt,
                e
            ))
            .Concat(
                unbans.Select(unban => new Act(
                    (unban.Platform, unban.PlatformUserId),
                    IsBan: false,
                    unban.At,
                    Entry: null
                ))
            )
            .ToLookup(act => act.Account);

        List<Configuration> rows = await db
            .Configurations.AsNoTracking()
            .Where(c =>
                c.BroadcasterId == channelId && c.Key.StartsWith(PersonConfigKeys.BanPrefix)
            )
            .ToListAsync(ct);
        _listed = rows.Select(row => new ListedBan(
                row.Key,
                row.CreatedAt,
                BanRecords.Read(row.Value)
            ))
            .GroupBy(row => PersonConfigKeys.AccountOf(row.Key))
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(row => row.Ban?.BannedAt ?? DateTime.MinValue).First()
            );

        HashSet<(string Platform, string Id)> accounts =
        [
            .. _acts.Select(acts => acts.Key).Union(_listed.Keys).Where(IsBanned),
        ];

        if (accounts.Count == 0)
            return BannedPeople.None;

        Dictionary<(string Platform, string Id), User> known = await db.HoldersOfAccountsAsync(
            db.Users.AsNoTracking(),
            accounts,
            ct
        );
        HashSet<Guid> userIds = known.Values.Select(user => user.Id).ToHashSet();
        foreach (
            ModerationHistoryEntry entry in ledger.Where(e =>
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

    public static IQueryable<Redemption> WithoutBanned(
        this IQueryable<Redemption> rows,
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
