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
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;

namespace NomNomzBot.Infrastructure.Moderation.MassBan;

/// <summary>
/// Decides what a mass ban does in each channel a moderator moderates (chat-client.md §3.5). The preview and the
/// request both read this one plan, so the list a moderator reviews is the list that runs.
/// </summary>
public sealed class MassBanChannelPlanner
{
    private readonly IOperatorModeratedChannelResolver _channels;
    private readonly IChannelAccessService _channelAccess;
    private readonly MassBanLiveChannels _liveChannels;
    private readonly IApplicationDbContext _db;
    private readonly ITwitchTokenResolver _tokens;
    private readonly TimeProvider _clock;

    public MassBanChannelPlanner(
        IOperatorModeratedChannelResolver channels,
        IChannelAccessService channelAccess,
        MassBanLiveChannels liveChannels,
        IApplicationDbContext db,
        ITwitchTokenResolver tokens,
        TimeProvider clock
    )
    {
        _tokens = tokens;
        _channels = channels;
        _channelAccess = channelAccess;
        _liveChannels = liveChannels;
        _db = db;
        _clock = clock;
    }

    // "Attacked" is the server's own finding, never the request's claim (S-MOD-ATTACKED-PROOF): a channel is
    // attacked while a lockdown window (opened today only by a manual engage, SpamDefenseController) is open on it. The scope's
    // attacked list is ignored on purpose, because it would let a requester skip the live hold.
    private async Task<HashSet<Guid>> LoadAttackedChannelIdsAsync(
        IEnumerable<Guid> channelIds,
        CancellationToken ct
    )
    {
        List<Guid> ids = [.. channelIds.Distinct()];
        DateTime now = _clock.GetUtcNow().UtcDateTime;
        List<Guid> locked = await _db
            .LockdownWindows.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(w =>
                ids.Contains(w.BroadcasterId)
                && w.DeletedAt == null
                && w.RestoredAt == null
                && w.EndedAt == null
                && w.ExpiresAt > now
            )
            .Select(w => w.BroadcasterId)
            .ToListAsync(ct);
        return [.. locked];
    }

    /// <summary>One plan row per moderated channel, own channel first. Fails when Twitch cannot list them or their live state.</summary>
    public async Task<Result<IReadOnlyList<MassBanChannelPlan>>> PlanAsync(
        Guid operatorUserId,
        MassBanScope scope,
        IReadOnlyCollection<string>? targetUserIds = null,
        CancellationToken ct = default
    )
    {
        targetUserIds ??= [];
        Result<IReadOnlyList<TwitchModeratedChannel>> moderated = await _channels.ResolveAsync(
            operatorUserId,
            ct
        );
        if (moderated.IsFailure)
            return moderated.WithValue<IReadOnlyList<MassBanChannelPlan>>(default!);

        Result<HashSet<string>> live = await _liveChannels.FindLiveAsync(
            [.. moderated.Value.Select(c => c.BroadcasterId)],
            ct
        );
        if (live.IsFailure)
            return live.WithValue<IReadOnlyList<MassBanChannelPlan>>(default!);

        Guid ownChannelId = await _channelAccess.ResolveOwnChannelAsync(
            operatorUserId.ToString(),
            ct
        );
        Dictionary<string, Channel> rows = await LoadChannelRowsAsync(
            [.. moderated.Value.Select(c => c.BroadcasterId)],
            ct
        );
        HashSet<string> moderatorOptIns = await LoadModeratorOptInsAsync(operatorUserId, ct);
        HashSet<Guid> attacked = await LoadAttackedChannelIdsAsync(
            rows.Values.Select(r => r.Id),
            ct
        );
        HashSet<string> excluded = new(
            scope.ExcludedChannelLogins,
            StringComparer.OrdinalIgnoreCase
        );
        Dictionary<Guid, HashSet<string>> banned = await LoadBannedTargetsAsync(
            rows.Values.Select(r => r.Id),
            ownChannelId,
            targetUserIds,
            ct
        );

        List<MassBanChannelPlan> plans = new(moderated.Value.Count);
        foreach (TwitchModeratedChannel channel in moderated.Value)
        {
            Channel? row = rows.GetValueOrDefault(channel.BroadcasterId);
            Channel? served = row is not null && IsServed(row) ? row : null;
            bool isOwn = row is not null && row.Id == ownChannelId;
            bool isAttacked = row is not null && attacked.Contains(row.Id);
            bool isLive = live.Value.Contains(channel.BroadcasterId);
            string? optIn = OptInFor(
                isOwn,
                isAttacked,
                ownerOptedIn: row is { AcceptsModeratorMassBans: true },
                moderatorOptedIn: moderatorOptIns.Contains(channel.BroadcasterId)
            );
            string status = StatusFor(
                excluded.Contains(channel.BroadcasterLogin),
                optedIn: optIn is not null,
                allBanned: AllBanned(banned, row?.Id, targetUserIds),
                holdsWhileLive: !isOwn && !isAttacked,
                isLive,
                usesBot: served is not null
            );
            MassBanChannelPlan plan = new(
                channel,
                served,
                isOwn,
                isAttacked,
                isLive,
                status,
                optIn
            );
            plans.Add(
                plan with
                {
                    HeldByUs = await FindHeldByUsAsync(operatorUserId, plan, targetUserIds, ct),
                }
            );
        }
        return Result.Success<IReadOnlyList<MassBanChannelPlan>>(plans);
    }

    /// <summary>Whether a request of this moderator may act in the channel now: the same opt-in as in a plan.</summary>
    public async Task<bool> IsOptedInAsync(
        Guid operatorUserId,
        string channelTwitchId,
        CancellationToken ct = default
    )
    {
        Dictionary<string, Channel> rows = await LoadChannelRowsAsync([channelTwitchId], ct);
        Channel? row = rows.GetValueOrDefault(channelTwitchId);
        Guid ownChannelId = await _channelAccess.ResolveOwnChannelAsync(
            operatorUserId.ToString(),
            ct
        );
        HashSet<string> moderatorOptIns = await LoadModeratorOptInsAsync(operatorUserId, ct);
        string? optIn = OptInFor(
            isOwn: row is not null && row.Id == ownChannelId,
            isAttacked: false,
            ownerOptedIn: row is { AcceptsModeratorMassBans: true },
            moderatorOptedIn: moderatorOptIns.Contains(channelTwitchId)
        );
        return optIn is not null;
    }

    // The rest of an already banned channel is held by hand. Without the grant this moderator could not free an
    // account that is handed over, so nothing is noted. In the own channel a list bans over a restriction, so only
    // a ban makes that channel already banned; a nuke only restricts there, so both hold the account for it.
    private async Task<IReadOnlySet<string>> FindHeldByUsAsync(
        Guid operatorUserId,
        MassBanChannelPlan plan,
        IReadOnlyCollection<string> targetUserIds,
        CancellationToken ct
    )
    {
        if (
            targetUserIds.Count == 0
            || plan.Status
                is not (MassBanChannelStatus.AlreadyBanned or MassBanChannelStatus.Banning)
        )
            return new HashSet<string>();
        string action = plan.Status switch
        {
            MassBanChannelStatus.AlreadyBanned => plan.Action,
            _ => MassBanAction.Restrict,
        };
        bool mayAct =
            action == MassBanAction.Ban
            || await _tokens.HasUserScopeAsync(
                operatorUserId,
                TwitchScopes.ModeratorManageSuspiciousUsers,
                ct
            );
        if (!mayAct)
            return new HashSet<string>();

        string channelTwitchId = plan.Channel.BroadcasterId;
        HashSet<string> held = await MassBanHandOver.FindPlacedByOthersAsync(
            _db,
            requestId: null,
            (channelTwitchId, action),
            targetUserIds,
            ct
        );
        // A nuke does not know that its restriction was lifted by hand; this memory does.
        if (action == MassBanAction.Restrict)
            held.ExceptWith(
                await MassBanLiftedAccounts.FindAsync(_db, channelTwitchId, targetUserIds, ct)
            );
        return held;
    }

    /// <summary>
    /// The channels among these whose streamer signed up here, so only their own switch
    /// (<c>Channel.AcceptsModeratorMassBans</c>) puts them in a mass ban (WP-MOD-50). A moderator's recorded word
    /// counts nowhere among them, also when the streamer deleted the channel later.
    /// </summary>
    public async Task<IReadOnlyList<string>> FindDecidedByStreamerAsync(
        IReadOnlyCollection<string> broadcasterTwitchIds,
        CancellationToken ct = default
    ) =>
        await _db
            .Channels.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(c =>
                c.IsOnboarded
                && c.TwitchChannelId != null
                && broadcasterTwitchIds.Contains(c.TwitchChannelId)
            )
            .Select(c => c.TwitchChannelId!)
            .ToListAsync(ct);

    // The strongest reason a channel is in, or null when nobody opted it in (owner 2026-10-06: opt-in only).
    // An attack alone never opts a channel in (WP-MOD-06): only the streamer's or the moderator's yes does.
    private static string? OptInFor(
        bool isOwn,
        bool isAttacked,
        bool ownerOptedIn,
        bool moderatorOptedIn
    )
    {
        if (isOwn)
            return MassBanOptInSource.Own;
        if (!ownerOptedIn && !moderatorOptedIn)
            return null;
        if (isAttacked)
            return MassBanOptInSource.Attacked;
        if (ownerOptedIn)
            return MassBanOptInSource.Owner;
        return moderatorOptedIn ? MassBanOptInSource.Moderator : null;
    }

    // Accounts already banned in each channel, among this request's accounts: by an earlier mass ban (its mark is
    // cleared on unban) or another way the bot saw. Unknown counts as not banned, and no Twitch call is made.
    private async Task<Dictionary<Guid, HashSet<string>>> LoadBannedTargetsAsync(
        IEnumerable<Guid> channelIds,
        Guid ownChannelId,
        IReadOnlyCollection<string> targetUserIds,
        CancellationToken ct
    )
    {
        if (targetUserIds.Count == 0)
            return [];

        List<Guid> ids = [.. channelIds.Distinct()];
        Dictionary<Guid, HashSet<string>> banned = await LoadMassBannedTargetsAsync(
            ids,
            ownChannelId,
            targetUserIds,
            ct
        );
        foreach (
            (Guid channelId, string twitchUserId) in await LoadOtherWayBansAsync(
                ids,
                targetUserIds,
                ct
            )
        )
        {
            if (!banned.TryGetValue(channelId, out HashSet<string>? accounts))
                banned[channelId] = accounts = [];
            accounts.Add(twitchUserId);
        }
        return banned;
    }

    // A ban the bot saw in a channel (EventSub, any source) counts while no later unban of that account followed.
    private async Task<List<(Guid ChannelId, string TwitchUserId)>> LoadOtherWayBansAsync(
        List<Guid> ids,
        IReadOnlyCollection<string> targetUserIds,
        CancellationToken ct
    )
    {
        // Cross-channel by nature, so the ambient tenant filter is lifted.
        var events = await _db
            .ModerationHistoryEntries.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(e =>
                ids.Contains(e.BroadcasterId)
                && e.Provider == AuthEnums.Platform.Twitch
                && targetUserIds.Contains(e.SubjectTwitchUserId)
                && (
                    e.ActionType == ModerationHistoryEntryKinds.Ban
                    || e.ActionType == ModerationHistoryEntryKinds.Unban
                )
            )
            .Select(e => new
            {
                e.BroadcasterId,
                e.SubjectTwitchUserId,
                e.ActionType,
                e.OccurredAt,
            })
            .ToListAsync(ct);
        return
        [
            .. events
                .GroupBy(e => (e.BroadcasterId, e.SubjectTwitchUserId))
                .Where(g =>
                    g.OrderByDescending(e => e.OccurredAt).First().ActionType
                    == ModerationHistoryEntryKinds.Ban
                )
                .Select(g => g.Key),
        ];
    }

    // Accounts an earlier mass ban banned in each channel, among this request's accounts. In the own channel a
    // restriction of another moderator does not count: this list bans there.
    private async Task<Dictionary<Guid, HashSet<string>>> LoadMassBannedTargetsAsync(
        List<Guid> ids,
        Guid ownChannelId,
        IReadOnlyCollection<string> targetUserIds,
        CancellationToken ct
    )
    {
        // The batches load whole and the targets filter here: a target filter that reads the outer batch needs
        // SQL APPLY, which SQLite (self-host) cannot run.
        var batches = await _db
            .MassBanBatches.AsNoTracking()
            .Where(b => b.ChannelId != null && ids.Contains(b.ChannelId.Value))
            .Where(b => b.ChannelId != ownChannelId || b.Action == MassBanAction.Ban)
            .Select(b => new { ChannelId = b.ChannelId!.Value, b.Targets })
            .ToListAsync(ct);
        return batches
            .GroupBy(b => b.ChannelId)
            .ToDictionary(
                g => g.Key,
                g =>
                    g.SelectMany(b => b.Targets)
                        .Where(t => t.Banned && targetUserIds.Contains(t.TwitchUserId))
                        .Select(t => t.TwitchUserId)
                        .ToHashSet()
            );
    }

    private static bool AllBanned(
        Dictionary<Guid, HashSet<string>> banned,
        Guid? channelId,
        IReadOnlyCollection<string> targetUserIds
    ) =>
        channelId is { } id
        && targetUserIds.Count > 0
        && banned.TryGetValue(id, out HashSet<string>? done)
        && targetUserIds.All(done.Contains);

    // The moderator's exclusion and a missing opt-in win over everything; then a channel that has every account
    // banned already is skipped; after that only a live channel waits.
    private static string StatusFor(
        bool excluded,
        bool optedIn,
        bool allBanned,
        bool holdsWhileLive,
        bool isLive,
        bool usesBot
    )
    {
        if (excluded)
            return MassBanChannelStatus.Excluded;
        if (!optedIn)
            return MassBanChannelStatus.NotOptedIn;
        if (allBanned)
            return MassBanChannelStatus.AlreadyBanned;
        if (!holdsWhileLive || !isLive)
            return MassBanChannelStatus.Banning;
        return usesBot switch
        {
            true => MassBanChannelStatus.AwaitingApproval,
            false => MassBanChannelStatus.HeldUntilOffline,
        };
    }

    // The channels this moderator recorded a permission for, without those whose streamer decides.
    private async Task<HashSet<string>> LoadModeratorOptInsAsync(
        Guid operatorUserId,
        CancellationToken ct
    )
    {
        HashSet<string> optedIn = await _db
            .ModeratorMassBanOptIns.AsNoTracking()
            .Where(o => o.OperatorUserId == operatorUserId)
            .Select(o => o.BroadcasterTwitchId)
            .ToHashSetAsync(ct);
        optedIn.ExceptWith(await FindDecidedByStreamerAsync(optedIn, ct));
        return optedIn;
    }

    // A channel row per Twitch id; when one Twitch channel has several rows, the one the bot serves speaks for it.
    private async Task<Dictionary<string, Channel>> LoadChannelRowsAsync(
        List<string> twitchIds,
        CancellationToken ct
    )
    {
        List<Channel> rows = await _db
            .Channels.AsNoTracking()
            .Where(c => c.TwitchChannelId != null && twitchIds.Contains(c.TwitchChannelId))
            .ToListAsync(ct);
        return rows.GroupBy(c => c.TwitchChannelId!)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(IsServed).First());
    }

    // Only a channel the bot serves can hear a notice or answer with !allow massban.
    private static bool IsServed(Channel channel) =>
        channel is { Enabled: true, IsOnboarded: true, Status: AuthEnums.ChannelStatus.Active };
}

/// <summary>
/// One channel of a mass ban: the Twitch channel, its bot channel when the bot serves it, and its
/// <see cref="MassBanChannelStatus"/>.
/// </summary>
public sealed record MassBanChannelPlan(
    TwitchModeratedChannel Channel,
    Channel? ServedChannel,
    bool IsOwnChannel,
    bool IsAttacked,
    bool IsLive,
    string Status,
    string? OptIn
)
{
    /// <summary>
    /// The accounts another list or nuke holds there. In an <see cref="MassBanChannelStatus.AlreadyBanned"/> channel
    /// a list or nuke notes them and asks nothing of Twitch. In a <see cref="MassBanChannelStatus.Banning"/> channel
    /// only a nuke reads them; a list finds out when it runs.
    /// </summary>
    public IReadOnlySet<string> HeldByUs { get; init; } = new HashSet<string>();

    /// <summary>What the batch does there: a ban in the moderator's own channel, a restrict anywhere else.</summary>
    public string Action =>
        IsOwnChannel switch
        {
            true => MassBanAction.Ban,
            false => MassBanAction.Restrict,
        };

    /// <summary>The own and attacked channels ban even while live; every other channel waits while it is live.</summary>
    public bool HoldsWhileLive => !IsOwnChannel && !IsAttacked;

    /// <summary>Whether a batch is created for this channel at all.</summary>
    public bool IsIncluded =>
        Status
            is not (
                MassBanChannelStatus.Excluded
                or MassBanChannelStatus.NotOptedIn
                or MassBanChannelStatus.AlreadyBanned
            );
}
