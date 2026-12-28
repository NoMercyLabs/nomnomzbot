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
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.Entities;

namespace NomNomzBot.Infrastructure.Moderation.MassBan;

/// <summary>
/// Takes a shared ban list back at the pace the list itself ran. A <see cref="MassBanBatchTarget.Banned"/> account
/// with a <see cref="MassBanBatchTarget.NextAttemptAt"/> is one that still has to be lifted, so a restart resumes.
/// </summary>
public sealed class MassBanTakeBackService(
    IApplicationDbContext db,
    ITwitchModerationApi moderation,
    IChannelAccessService channelAccess,
    IOutboundSanctionAccessor sanctions,
    StandingRestriction standing,
    TimeProvider clock,
    ILogger<MassBanTakeBackService> logger
) : IMassBanTakeBackService
{
    private const int MaxErrorLength = 500;

    public async Task<Result<MassBanTakeBackDto>> RequestAsync(
        Guid operatorUserId,
        Guid batchId,
        CancellationToken ct = default
    )
    {
        MassBanBatch? asked = await db
            .MassBanBatches.AsNoTracking()
            .FirstOrDefaultAsync(
                batch => batch.Id == batchId && batch.OperatorUserId == operatorUserId,
                ct
            );
        if (asked is null)
            return Result.Failure<MassBanTakeBackDto>("Unknown mass ban.", "NOT_FOUND");

        // One request makes one batch per channel, all with the same moment.
        List<MassBanBatch> list = await db
            .MassBanBatches.Include(batch => batch.Targets)
            .Where(batch =>
                batch.OperatorUserId == operatorUserId && batch.RequestedAt == asked.RequestedAt
            )
            .ToListAsync(ct);
        if (await IsOlderThanActionsAsync(list, operatorUserId, ct))
            return Result.Failure<MassBanTakeBackDto>(
                "This list is too old: the bot did not record yet where it banned and where it restricted. Lift these accounts by hand.",
                "VALIDATION_FAILED"
            );

        int letGo = await LetGoOfOthersAsync(list, ct);
        MassBanTakeBackDto queued = Queue(list, clock.GetUtcNow().UtcDateTime);
        if (queued.Lifting + queued.Stopped + letGo == 0)
            return Result.Failure<MassBanTakeBackDto>(
                "There is nothing left to take back from this list.",
                "VALIDATION_FAILED"
            );
        await db.SaveChangesAsync(ct);
        return Result.Success(queued with { Kept = queued.Kept + letGo });
    }

    public async Task<int> RunAsync(int maxAccounts, CancellationToken ct = default)
    {
        DateTime now = clock.GetUtcNow().UtcDateTime;
        MassBanBatch? batch = await db
            .MassBanBatches.Include(row => row.Targets)
            .Where(row => row.Targets.Any(target => target.Banned && target.NextAttemptAt <= now))
            .OrderBy(row => row.RequestedAt)
            .FirstOrDefaultAsync(ct);
        if (batch is null)
            return 0;

        List<MassBanBatchTarget> slice =
        [
            .. batch
                .Targets.Where(target => target.Banned && target.NextAttemptAt <= now)
                .Take(maxAccounts),
        ];
        HashSet<string> bannedByOthers = await FindBannedByOthersAsync(batch, slice, ct);
        using (
            sanctions.Begin(OutboundSanction.UserAction("moderation:massban", batch.OperatorUserId))
        )
        {
            foreach (MassBanBatchTarget target in slice)
            {
                if (
                    target.Error == MassBanTargetMark.HeldBefore
                    || bannedByOthers.Contains(target.TwitchUserId)
                )
                    Settle(target, stillHeld: true, MassBanTargetMark.HeldBefore);
                else if (await HandOverAsync(batch, target, ct))
                    Settle(target, stillHeld: false, MassBanTargetMark.OnAnotherList);
                else
                    await LiftAsync(batch, target, ct);
                await db.SaveChangesAsync(ct);
            }
        }
        return slice.Count;
    }

    private static MassBanTakeBackDto Queue(List<MassBanBatch> list, DateTime now)
    {
        int lifting = 0;
        int stopped = 0;
        int kept = 0;
        foreach (MassBanBatch batch in list)
        {
            batch.CompletedAt ??= now;
            foreach (MassBanBatchTarget target in batch.Targets)
            {
                if (target.ProcessedAt is null)
                {
                    // The due moment also catches an account the worker is banning at this very second.
                    target.ProcessedAt = now;
                    target.NextAttemptAt = now;
                    target.Error = MassBanTargetMark.TakenBack;
                    stopped++;
                }
                else if (target is { Banned: true, Error: MassBanTargetMark.HeldBefore })
                    kept++;
                else if (target is { Banned: true, NextAttemptAt: null })
                {
                    target.Attempts = 0;
                    target.NextAttemptAt = now;
                    lifting++;
                }
            }
        }
        return new(list.Count, lifting, stopped, kept);
    }

    // In the moderator's own channel a list always bans. A batch there that says restrict dates from before the
    // action was recorded, so nobody knows what the rest of that list did.
    private async Task<bool> IsOlderThanActionsAsync(
        List<MassBanBatch> list,
        Guid operatorUserId,
        CancellationToken ct
    )
    {
        Guid ownChannelId = await channelAccess.ResolveOwnChannelAsync(
            operatorUserId.ToString(),
            ct
        );
        return list.Any(batch =>
            batch.ChannelId == ownChannelId && batch.Action == MassBanAction.Restrict
        );
    }

    // A ban from before the list, or from after the list banned, is a moderator's own decision.
    private async Task<HashSet<string>> FindBannedByOthersAsync(
        MassBanBatch batch,
        List<MassBanBatchTarget> slice,
        CancellationToken ct
    )
    {
        if (batch.Action != MassBanAction.Ban)
            return [];

        Dictionary<string, DateTime> bannedAt = await MassBanAccountFacts.LastBannedAtAsync(
            db,
            batch.ChannelId,
            [.. slice.Select(target => target.TwitchUserId)],
            ct
        );
        return
        [
            .. slice
                .Where(target =>
                    bannedAt.TryGetValue(target.TwitchUserId, out DateTime at)
                    && (
                        at < EarliestOwnBan(batch, target)
                        || at > target.ProcessedAt + MassBanAccountFacts.OwnBanReportDelay
                    )
                )
                .Select(target => target.TwitchUserId),
        ];
    }

    // A ban this list took over from an older one was placed before this list was asked for.
    private static DateTime EarliestOwnBan(MassBanBatch batch, MassBanBatchTarget target) =>
        target.ProcessedAt switch
        {
            { } placedAt when placedAt < batch.RequestedAt => placedAt
                - MassBanAccountFacts.OwnBanReportDelay,
            _ => batch.RequestedAt,
        };

    // Another list or nuke that still stands holds the account too: it takes over, so taking that one back frees it.
    private Task<bool> HandOverAsync(
        MassBanBatch batch,
        MassBanBatchTarget target,
        CancellationToken ct
    ) => MassBanHandOver.ToStandingRequestAsync(db, HoldOf(batch, target), ct);

    private static PlacedHold HoldOf(MassBanBatch batch, MassBanBatchTarget target) =>
        new(
            batch.Id,
            batch.ChannelTwitchId,
            batch.Action,
            target.TwitchUserId,
            PlacedAt: target.ProcessedAt ?? batch.RequestedAt
        );

    // An account that another request placed is let go here at once. Otherwise that request would later hand it to
    // this list, which nobody takes back again. Returns how many were let go.
    private async Task<int> LetGoOfOthersAsync(List<MassBanBatch> list, CancellationToken ct)
    {
        int letGo = 0;
        foreach (MassBanBatch batch in list)
        {
            List<MassBanBatchTarget> met =
            [
                .. batch.Targets.Where(target =>
                    target is { Banned: true, Error: MassBanTargetMark.HeldBefore }
                ),
            ];
            if (met.Count == 0)
                continue;
            HashSet<string> placed = await MassBanHandOver.FindPlacedByOthersAsync(
                db,
                batch.Id,
                (batch.ChannelTwitchId, batch.Action),
                [.. met.Select(target => target.TwitchUserId)],
                ct
            );
            foreach (
                MassBanBatchTarget target in met.Where(held => placed.Contains(held.TwitchUserId))
            )
            {
                Settle(target, stillHeld: false, MassBanTargetMark.OnAnotherList);
                letGo++;
            }
        }
        return letGo;
    }

    private async Task LiftAsync(
        MassBanBatch batch,
        MassBanBatchTarget target,
        CancellationToken ct
    )
    {
        Result lifted = await CallLiftAsync(batch, target, ct);
        target.Attempts++;
        if (lifted.IsSuccess)
        {
            Settle(target, stillHeld: false, MassBanTargetMark.TakenBack);
            return;
        }

        string error = $"{lifted.ErrorMessage} {lifted.ErrorDetail}".Trim();
        Settle(
            target,
            stillHeld: true,
            error.Length > MaxErrorLength ? error[..MaxErrorLength] : error
        );
        if (
            MassBanRetryPolicy.IsTransient(lifted)
            && target.Attempts < MassBanRetryPolicy.MaxAttempts
        )
            target.NextAttemptAt =
                clock.GetUtcNow().UtcDateTime + MassBanRetryPolicy.DelayAfter(target.Attempts);
        logger.LogWarning(
            "Mass ban taken back in {Channel}: {Target} was not lifted (attempt {Attempt}): {Error}",
            batch.ChannelLogin,
            target.TwitchUserId,
            target.Attempts,
            target.Error
        );
    }

    // A call that throws is a transport failure like any other: it is retried, never left to jam the list.
    private async Task<Result> CallLiftAsync(
        MassBanBatch batch,
        MassBanBatchTarget target,
        CancellationToken ct
    )
    {
        try
        {
            Result placed = await standing.PlaceAsync(HoldOf(batch, target), ct);
            if (placed.IsFailure)
                return placed;

            return (batch.Action == MassBanAction.Ban) switch
            {
                true => await moderation.UnbanAsOperatorAsync(
                    batch.OperatorUserId,
                    batch.ChannelTwitchId,
                    target.TwitchUserId,
                    ct
                ),
                false => await moderation.RemoveSuspiciousStatusAsOperatorAsync(
                    batch.OperatorUserId,
                    batch.ChannelTwitchId,
                    target.TwitchUserId,
                    ct
                ),
            };
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            return Result.Failure(ex.Message, TwitchErrorCodes.Transport);
        }
    }

    private static void Settle(MassBanBatchTarget target, bool stillHeld, string note)
    {
        target.Banned = stillHeld;
        target.Error = note;
        target.NextAttemptAt = null;
    }
}
