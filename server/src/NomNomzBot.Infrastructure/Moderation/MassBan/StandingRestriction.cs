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
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.Entities;

namespace NomNomzBot.Infrastructure.Moderation.MassBan;

/// <summary>
/// Puts the restriction of another list or nuke in place before a ban is lifted, so the account is never free in
/// between. Twitch does not say whether a banned account can hold a restriction, so that request only kept a note.
/// </summary>
public sealed class StandingRestriction(
    IApplicationDbContext db,
    ITwitchModerationApi moderation,
    MassBanChannelPlanner planner,
    ILowTrustStatusService flags
)
{
    /// <summary>
    /// Success when the ban may go: the restriction is in place and stored, or nobody asks for one. A failure means
    /// Twitch refused the restriction, so the ban has to stay.
    /// </summary>
    internal async Task<Result> PlaceAsync(PlacedHold ban, CancellationToken ct)
    {
        if (ban.Action != MassBanAction.Ban)
            return Result.Success();

        List<Claim> claims = await FindClaimsAsync(ban, ct);
        List<Claim> allowed = [];
        foreach (Claim claim in claims)
            if (await planner.IsOptedInAsync(claim.ModeratorId, ban.ChannelTwitchId, ct))
                allowed.Add(claim);
        if (allowed.Count == 0)
            return Result.Success();

        Guid? channelId = await db
            .Channels.IgnoreQueryFilters()
            .Where(channel => channel.TwitchChannelId == ban.ChannelTwitchId)
            .Select(channel => (Guid?)channel.Id)
            .FirstOrDefaultAsync(ct);
        bool placedBefore = claims.Exists(claim => claim.PlacedIt);
        if (!placedBefore && await IsRestrictedByHandAsync(channelId, ban.TwitchUserId, ct))
            return Result.Success();

        Result asked = await AskTwitchAsync(ban, allowed, placedBefore, ct);
        // The streamer and the bot are never restricted, so there is nothing to wait for.
        if (ProtectedAccounts.IsRefusal(asked.ErrorCode))
            return Result.Success();
        if (asked.IsSuccess)
            await StoreAsync(channelId, ban.TwitchUserId, ct);
        return asked;
    }

    // One yes is enough, so the requests that already placed the restriction are asked first.
    private async Task<Result> AskTwitchAsync(
        PlacedHold ban,
        List<Claim> claims,
        bool placedBefore,
        CancellationToken ct
    )
    {
        Result refused = Result.Success();
        foreach (Claim claim in claims.OrderByDescending(claim => claim.PlacedIt))
        {
            Result<TwitchSuspiciousUserStatus> placed =
                await moderation.RestrictAsOperatorUnlessProtectedAsync(
                    db,
                    claim.ModeratorId,
                    ban.ChannelTwitchId,
                    ban.TwitchUserId,
                    ct
                );
            if (placed.IsSuccess && !claim.PlacedIt)
                claim.TakeOver();
            if (placed.IsSuccess || (placedBefore && GuardedBan.IsAlreadyRestricted(placed)))
                return Result.Success();
            refused = BanStays(placed);
        }
        return refused;
    }

    // Every list and nuke that wants the account restricted here. An account a moderator freed by hand stays free.
    private async Task<List<Claim>> FindClaimsAsync(PlacedHold ban, CancellationToken ct)
    {
        List<MassBanBatchTarget> listed = await MassBanHandOver
            .StandingOnLists(db, ban, MassBanAction.Restrict)
            .ToListAsync(ct);
        List<NetworkNukeLeg> nuked = await MassBanHandOver.StandingOnNukesAsync(
            db,
            ban,
            MassBanAction.Restrict,
            ct
        );
        if (listed.Count + nuked.Count == 0)
            return [];
        HashSet<string> lifted = await MassBanAccountFacts.LiftedByHandAsync(
            db,
            ban.ChannelTwitchId,
            [ban.TwitchUserId],
            ct
        );
        if (lifted.Count > 0)
            return [];

        List<Guid> batchIds = [.. listed.Select(target => target.MassBanBatchId)];
        Dictionary<Guid, Guid> moderators = await db
            .MassBanBatches.Where(batch => batchIds.Contains(batch.Id))
            .ToDictionaryAsync(batch => batch.Id, batch => batch.OperatorUserId, ct);
        return
        [
            .. listed.Select(target => new Claim(
                moderators[target.MassBanBatchId],
                PlacedIt: target.Error is null,
                TakeOver: () => target.TakeOver(ban.PlacedAt)
            )),
            .. nuked.Select(leg => new Claim(
                leg.Nuke.InitiatedByUserId ?? Guid.Empty,
                PlacedIt: leg.StillHolds,
                TakeOver: () => leg.TakeOver(ban.PlacedAt)
            )),
        ];
    }

    private async Task<bool> IsRestrictedByHandAsync(
        Guid? channelId,
        string twitchUserId,
        CancellationToken ct
    )
    {
        HashSet<string> restricted = await MassBanAccountFacts.RestrictedNowAsync(
            db,
            channelId,
            [twitchUserId],
            ct
        );
        return restricted.Count > 0;
    }

    // Stored before the unban: its report then finds a restricted account and leaves the other request alone.
    private async Task StoreAsync(Guid? channelId, string twitchUserId, CancellationToken ct)
    {
        if (channelId is { } knownChannelId)
            await flags.ApplyAsync(
                knownChannelId,
                twitchUserId,
                LowTrustStatuses.Restricted,
                banEvasionEvaluation: null,
                ct
            );
        await db.SaveChangesAsync(ct);
    }

    // The code and the "(5xx)" text stay: MassBanRetryPolicy reads both.
    private static Result BanStays(Result refusal) =>
        Result.Failure(
            $"Another request still restricts this account here and Twitch refused that restriction, so the ban stays: {refusal.ErrorMessage}",
            refusal.ErrorCode,
            refusal.ErrorDetail
        );

    /// <summary>One request that wants the restriction. <see cref="PlacedIt"/> is false when it only kept a note.</summary>
    private sealed record Claim(Guid ModeratorId, bool PlacedIt, Action TakeOver);
}
