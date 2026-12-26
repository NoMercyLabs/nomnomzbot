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
using NomNomzBot.Domain.Moderation.Entities;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// Gives a person who erased their data and comes back with the same account what is still held against them. Call it
/// where an account gets a user, before the save, so the account and its rulings arrive together.
/// </summary>
internal sealed class ReturningPerson
{
    private readonly IApplicationDbContext _db;
    private readonly Guid _userId;
    private readonly KeptRulings _rulings;

    private ReturningPerson(
        IApplicationDbContext db,
        Guid userId,
        IReadOnlyList<UserIdentity> marks
    )
    {
        _db = db;
        _userId = userId;
        _rulings = new(
            db,
            [.. marks.Select(mark => mark.UserId).Distinct()],
            marks[0].Provider,
            marks[0].ProviderUserId
        );
    }

    public static Task TakeRulingsAsync(
        IApplicationDbContext db,
        Guid userId,
        string provider,
        string accountId,
        CancellationToken cancellationToken
    ) =>
        TakeRulingsAsync(
            db,
            provider,
            new Dictionary<string, Guid> { [accountId] = userId },
            cancellationToken
        );

    /// <param name="holders">The user of each account id that gets one now.</param>
    public static async Task TakeRulingsAsync(
        IApplicationDbContext db,
        string provider,
        IReadOnlyDictionary<string, Guid> holders,
        CancellationToken cancellationToken
    )
    {
        List<string> accountIds = [.. holders.Keys];
        List<UserIdentity> marks = await db
            .UserIdentities.IgnoreQueryFilters()
            .Where(PersonAccountRows.IsMark)
            .Where(mark => mark.Provider == provider && accountIds.Contains(mark.ProviderUserId))
            .ToListAsync(cancellationToken);
        // All marks of one account go together: two old users can hold a row in the same channel.
        foreach (
            IGrouping<string, UserIdentity> account in marks
                .Where(mark => mark.UserId != holders[mark.ProviderUserId])
                .GroupBy(mark => mark.ProviderUserId)
        )
        {
            List<UserIdentity> theirs = [.. account];
            ReturningPerson person = new(db, holders[account.Key], theirs);
            await person.TakeAsync(theirs, cancellationToken);
        }
    }

    private async Task TakeAsync(List<UserIdentity> marks, CancellationToken cancellationToken)
    {
        await TakeRowsAsync(cancellationToken);
        await TakeTotalsAsync(cancellationToken);
        await TakeTrustAsync(cancellationToken);
        await TakeEscalationsAsync(cancellationToken);
        await TakeBlocksAsync(marks, cancellationToken);
        // The mark stays as proof of who held the account; with a name it is no mark any more.
        foreach (UserIdentity mark in marks)
        {
            mark.UserId = _userId;
            mark.ProviderUsername = mark.ProviderUserId;
        }
    }

    private async Task TakeRowsAsync(CancellationToken cancellationToken)
    {
        foreach (
            ModerationHistoryEntry entry in await _rulings.History.ToListAsync(cancellationToken)
        )
            entry.SubjectUserId = _userId;
        foreach (NetworkNukeBatch batch in await _rulings.Nukes.ToListAsync(cancellationToken))
            batch.TargetUserId = _userId;
        foreach (ViewerReport report in await _rulings.Reports.ToListAsync(cancellationToken))
            report.ReportedUserId = _userId;
    }

    private async Task TakeTotalsAsync(CancellationToken cancellationToken)
    {
        List<UserModerationHistory> kept = await _rulings.Totals.ToListAsync(cancellationToken);
        List<Guid> channels = [.. kept.Select(total => total.BroadcasterId)];
        List<UserModerationHistory> own = await _db
            .UserModerationHistories.IgnoreQueryFilters()
            .Where(total =>
                total.SubjectUserId == _userId && channels.Contains(total.BroadcasterId)
            )
            .ToListAsync(cancellationToken);
        TakeOnePerChannel(
            _db.UserModerationHistories,
            kept,
            own,
            total => total.BroadcasterId,
            total => total.SubjectUserId = _userId,
            Add
        );
    }

    private static void Add(UserModerationHistory into, UserModerationHistory total)
    {
        into.TimeoutCount += total.TimeoutCount;
        into.BanCount += total.BanCount;
        into.WarningCount += total.WarningCount;
        into.MessagesDeletedCount += total.MessagesDeletedCount;
        if (total.LastActionAt is not null && !(into.LastActionAt >= total.LastActionAt))
        {
            into.LastActionAt = total.LastActionAt;
            into.LastActionType = total.LastActionType;
        }
        into.FirstSeenAt = new[] { into.FirstSeenAt, total.FirstSeenAt }.Min();
    }

    private async Task TakeTrustAsync(CancellationToken cancellationToken)
    {
        List<UserTrustScore> kept = await _rulings.Trust.ToListAsync(cancellationToken);
        List<Guid> channels = [.. kept.Select(score => score.BroadcasterId)];
        List<UserTrustScore> own = await _db
            .UserTrustScores.IgnoreQueryFilters()
            .Where(score =>
                score.SubjectUserId == _userId && channels.Contains(score.BroadcasterId)
            )
            .ToListAsync(cancellationToken);
        TakeOnePerChannel(
            _db.UserTrustScores,
            kept,
            own,
            score => score.BroadcasterId,
            score => score.SubjectUserId = _userId,
            Add
        );
    }

    private static void Add(UserTrustScore into, UserTrustScore score)
    {
        into.TrustScore = Math.Min(into.TrustScore, score.TrustScore);
        into.HeatScore = Math.Max(into.HeatScore, score.HeatScore);
        into.LastHeatEventAt = new[] { into.LastHeatEventAt, score.LastHeatEventAt }.Max();
    }

    private async Task TakeEscalationsAsync(CancellationToken cancellationToken)
    {
        List<ModerationEscalationState> kept = await _rulings.Escalations.ToListAsync(
            cancellationToken
        );
        List<Guid> channels = [.. kept.Select(state => state.BroadcasterId)];
        List<ModerationEscalationState> own = await _db
            .ModerationEscalationStates.IgnoreQueryFilters()
            .Where(state =>
                state.SubjectUserId == _userId && channels.Contains(state.BroadcasterId)
            )
            .ToListAsync(cancellationToken);
        TakeOnePerChannel(
            _db.ModerationEscalationStates,
            kept,
            own,
            state => state.BroadcasterId,
            state => state.SubjectUserId = _userId,
            Add
        );
    }

    private static void Add(ModerationEscalationState into, ModerationEscalationState state)
    {
        into.OffenseCount = Math.Max(into.OffenseCount, state.OffenseCount);
        into.WindowStartedAt = new[] { into.WindowStartedAt, state.WindowStartedAt }.Max();
        into.LastOffenseAt = new[] { into.LastOffenseAt, state.LastOffenseAt }.Max();
    }

    // These tables hold one row per person and channel, so a second row is added to the first.
    private static void TakeOnePerChannel<TRow>(
        DbSet<TRow> table,
        IReadOnlyList<TRow> kept,
        IReadOnlyList<TRow> own,
        Func<TRow, Guid> channelOf,
        Action<TRow> take,
        Action<TRow, TRow> add
    )
        where TRow : class
    {
        Dictionary<Guid, TRow> mine = own.ToDictionary(channelOf);
        foreach (TRow row in kept)
        {
            if (mine.TryAdd(channelOf(row), row))
            {
                take(row);
                continue;
            }
            add(mine[channelOf(row)], row);
            table.Remove(row);
        }
    }

    /// <summary>
    /// A block holds for every account of the person. While the old user can still come back, or is back, through
    /// another account, the block stays there and the new user gets a copy.
    /// </summary>
    private async Task TakeBlocksAsync(
        List<UserIdentity> marks,
        CancellationToken cancellationToken
    )
    {
        List<NetworkBlock> kept = await _rulings.Blocks.ToListAsync(cancellationToken);
        if (kept.Count == 0)
            return;

        List<Guid> old = [.. marks.Select(mark => mark.UserId)];
        List<Guid> taken = [.. marks.Select(mark => mark.Id)];
        List<UserIdentity> others = await _db
            .UserIdentities.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(identity => old.Contains(identity.UserId) && !taken.Contains(identity.Id))
            .ToListAsync(cancellationToken);
        HashSet<Guid> reachable =
        [
            .. others.Where(PersonAccountRows.LeadsBack).Select(identity => identity.UserId),
        ];
        List<NetworkBlock> own = await _db
            .NetworkBlocks.IgnoreQueryFilters()
            .Where(block => block.TargetUserId == _userId)
            .ToListAsync(cancellationToken);
        foreach (NetworkBlock block in kept)
        {
            bool isStillNeeded = reachable.Contains(block.TargetUserId);
            if (own.Any(mine => IsSameRuling(mine, block)))
            {
                if (!isStillNeeded)
                    _db.NetworkBlocks.Remove(block);
                continue;
            }

            if (isStillNeeded)
            {
                NetworkBlock copy = CopyOf(block);
                _db.NetworkBlocks.Add(copy);
                own.Add(copy);
                continue;
            }

            block.TargetUserId = _userId;
            own.Add(block);
        }
    }

    private static bool IsSameRuling(NetworkBlock left, NetworkBlock right) =>
        left.AppliedAt == right.AppliedAt
        && left.AppliedByPrincipalId == right.AppliedByPrincipalId
        && left.TargetTwitchUserId == right.TargetTwitchUserId;

    private NetworkBlock CopyOf(NetworkBlock block) =>
        new()
        {
            TargetUserId = _userId,
            TargetTwitchUserId = block.TargetTwitchUserId,
            TargetDisplayName = block.TargetDisplayName,
            Reason = block.Reason,
            Justification = block.Justification,
            AppliedByPrincipalId = block.AppliedByPrincipalId,
            AppliedAt = block.AppliedAt,
            TenantCount = block.TenantCount,
            ChannelCount = block.ChannelCount,
            Status = block.Status,
            LiftedByPrincipalId = block.LiftedByPrincipalId,
            LiftJustification = block.LiftJustification,
            LiftAttemptedAt = block.LiftAttemptedAt,
            LiftedAt = block.LiftedAt,
            RestoredChannelCount = block.RestoredChannelCount,
            LiftFailedChannelIds = block.LiftFailedChannelIds,
        };
}
