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

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.Entities;

namespace NomNomzBot.Infrastructure.Moderation.MassBan;

/// <inheritdoc cref="ISharedRestrictionService" />
public sealed class SharedRestrictionService(
    IApplicationDbContext db,
    IModerationService moderation,
    ITwitchUsersApi twitchUsers
) : ISharedRestrictionService
{
    public async Task<Result<PagedList<SharedRestrictionDto>>> ListAsync(
        Guid channelId,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        string? channelTwitchId = await ChannelTwitchIdAsync(channelId, ct);
        List<Restriction> all = string.IsNullOrEmpty(channelTwitchId) switch
        {
            true => [],
            false => await FindAsync(channelId, channelTwitchId, ct),
        };
        List<Restriction> page =
        [
            .. all.OrderByDescending(restriction => restriction.At ?? DateTime.MinValue)
                .ThenBy(restriction => restriction.TwitchUserId, StringComparer.Ordinal)
                .Skip((pagination.Page - 1) * pagination.PageSize)
                .Take(pagination.PageSize),
        ];
        Dictionary<string, string> names = await NamesAsync(
            [.. page.Select(restriction => restriction.TwitchUserId)],
            ct
        );
        return Result.Success(
            new PagedList<SharedRestrictionDto>(
                [
                    .. page.Select(restriction => new SharedRestrictionDto(
                        restriction.TwitchUserId,
                        names.GetValueOrDefault(restriction.TwitchUserId),
                        restriction.By,
                        restriction.At
                    )),
                ],
                pagination.Page,
                pagination.PageSize,
                all.Count
            )
        );
    }

    public async Task<Result> LiftAsync(
        Guid channelId,
        Guid operatorUserId,
        string twitchUserId,
        CancellationToken ct = default
    )
    {
        string? channelTwitchId = await ChannelTwitchIdAsync(channelId, ct);
        if (
            string.IsNullOrEmpty(channelTwitchId)
            || (await FindAsync(channelId, channelTwitchId, ct)).All(restriction =>
                restriction.TwitchUserId != twitchUserId
            )
        )
            return Result.Failure(
                "No shared ban list restricts this account here any more.",
                "NOT_FOUND"
            );

        Result<SuspiciousStatusDto> cleared = await moderation.ClearSuspiciousStatusAsync(
            channelId.ToString(),
            operatorUserId,
            twitchUserId,
            ct
        );
        if (cleared.IsFailure)
            return cleared;

        // Twitch also reports the lift, but that report can be late or lost, and a network nuke has no list to mark.
        await MassBanLiftMarks.MarkAsync(db, channelTwitchId, twitchUserId, ct);
        await MassBanLiftedAccounts.RememberAsync(db, channelId, [twitchUserId], ct);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    private Task<string?> ChannelTwitchIdAsync(Guid channelId, CancellationToken ct) =>
        db
            .Channels.Where(channel => channel.Id == channelId)
            .Select(channel => (string?)channel.TwitchChannelId)
            .FirstOrDefaultAsync(ct);

    // One entry per account: the newest request that holds it, else the mark a deleted list left on the flag.
    private async Task<List<Restriction>> FindAsync(
        Guid channelId,
        string channelTwitchId,
        CancellationToken ct
    )
    {
        var flags = await db
            .ChannelLowTrustStatuses.IgnoreQueryFilters()
            .Where(flag =>
                flag.BroadcasterId == channelId && flag.Status == LowTrustStatuses.Restricted
            )
            .Select(flag => new { flag.TwitchUserId, flag.PlacedBySharedList })
            .ToListAsync(ct);
        HashSet<string> flagged = [.. flags.Select(flag => flag.TwitchUserId)];

        List<Restriction> found =
        [
            .. await FromListsAsync(channelTwitchId, ct),
            .. (await FromNukesAsync(channelTwitchId, ct)).Where(nuked =>
                flagged.Contains(nuked.TwitchUserId)
            ),
            .. flags
                .Where(flag => flag.PlacedBySharedList)
                .Select(flag => new Restriction(flag.TwitchUserId, By: null, At: null)),
        ];
        HashSet<string> lifted = await MassBanLiftedAccounts.FindAsync(
            db,
            channelTwitchId,
            [.. found.Select(restriction => restriction.TwitchUserId)],
            ct
        );
        return
        [
            .. found
                .Where(restriction => !lifted.Contains(restriction.TwitchUserId))
                .GroupBy(restriction => restriction.TwitchUserId)
                .Select(same => same.MaxBy(restriction => restriction.At ?? DateTime.MinValue)!),
        ];
    }

    // An account that was restricted before the list came is the channel's own decision.
    private async Task<List<Restriction>> FromListsAsync(
        string channelTwitchId,
        CancellationToken ct
    ) =>
        await db
            .MassBanBatches.Where(batch =>
                batch.ChannelTwitchId == channelTwitchId && batch.Action == MassBanAction.Restrict
            )
            .SelectMany(
                batch =>
                    batch.Targets.Where(target =>
                        target.Banned
                        && (target.Error == null || target.Error != MassBanTargetMark.HeldBefore)
                    ),
                (batch, target) =>
                    new Restriction(
                        target.TwitchUserId,
                        batch.OperatorDisplayName,
                        batch.RequestedAt
                    )
            )
            .ToListAsync(ct);

    // A nuke keeps its records in the channel where it started, so this read crosses channels.
    private async Task<List<Restriction>> FromNukesAsync(
        string channelTwitchId,
        CancellationToken ct
    )
    {
        List<NetworkNukeBatch> nukes = await db
            .NetworkNukeBatches.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(nuke => nuke.DeletedAt == null)
            .ToListAsync(ct);
        if (nukes.Count == 0)
            return [];

        List<Guid> origins = [.. nukes.Select(nuke => nuke.OriginBroadcasterId).Distinct()];
        List<string> records = await db
            .Records.IgnoreQueryFilters()
            .Where(record =>
                origins.Contains(record.BroadcasterId)
                && record.RecordType == ModerationActionRecord.RecordType
                && record.DeletedAt == null
                && record.Data.Contains(SharedBanListRetention.RestrictLegMark)
            )
            .Select(record => record.Data)
            .ToListAsync(ct);
        ILookup<Guid?, NetworkNukeService.NukeActionData> here = records
            .Select(data => JsonSerializer.Deserialize<NetworkNukeService.NukeActionData>(data))
            .OfType<NetworkNukeService.NukeActionData>()
            .Where(leg => leg.ChannelTwitchId == channelTwitchId)
            .ToLookup(leg => leg.NetworkNukeBatchId);
        List<NetworkNukeBatch> reached =
        [
            .. nukes.Where(nuke => here[nuke.Id].Any(leg => leg.StillHolds(nuke.Status))),
        ];
        List<Guid?> askers = [.. reached.Select(nuke => nuke.InitiatedByUserId)];
        Dictionary<Guid, string> names = await db
            .Users.Where(user => askers.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.DisplayName, ct);
        return
        [
            .. reached.Select(nuke => new Restriction(
                nuke.TargetTwitchUserId ?? string.Empty,
                names.GetValueOrDefault(nuke.InitiatedByUserId ?? Guid.Empty),
                nuke.CreatedAt
            )),
        ];
    }

    // The bot has seen few of these accounts itself, so Twitch names the rest. Without an answer the id stays.
    private async Task<Dictionary<string, string>> NamesAsync(
        List<string> twitchUserIds,
        CancellationToken ct
    )
    {
        Dictionary<string, string> names = (
            await db
                .Users.Where(user => twitchUserIds.Contains(user.TwitchUserId!))
                .Select(user => new { user.TwitchUserId, user.DisplayName })
                .ToListAsync(ct)
        )
            .DistinctBy(user => user.TwitchUserId)
            .ToDictionary(user => user.TwitchUserId!, user => user.DisplayName);
        List<string> unknown = [.. twitchUserIds.Where(userId => !names.ContainsKey(userId))];
        if (unknown.Count == 0)
            return names;

        Result<IReadOnlyList<TwitchUser>> asked = await twitchUsers.GetUsersByIdsAsync(unknown, ct);
        if (asked.IsSuccess)
            foreach (TwitchUser user in asked.Value)
                names[user.Id] = user.DisplayName;
        return names;
    }

    private sealed record Restriction(string TwitchUserId, string? By, DateTime? At);
}
