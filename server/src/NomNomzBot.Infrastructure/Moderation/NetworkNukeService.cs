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
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation.MassBan;
using RecordEntity = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// The SuperMod network nuke (moderation.md §3.4, J.2a): the ban runs in the ORIGIN channel only, on its own
/// token. Every other channel the mass-ban planner would act in now (streamer opted in, not held while live)
/// gets a restrict on the actor's token, without the reason (WP-MOD-06). A failed leg marks the batch
/// <c>partial</c>. Every successful leg is one
/// <c>moderation_action</c> record carrying <c>Origin="network_nuke"</c> + <c>NetworkNukeBatchId</c> — the
/// exact set the one-shot revert walks.
/// </summary>
public sealed class NetworkNukeService(
    IApplicationDbContext db,
    IRoleResolver roles,
    ITwitchModerationApi twitchModeration,
    IEventBus eventBus,
    ICacheService cache,
    MassBanChannelPlanner planner,
    StandingRestriction standing,
    TimeProvider clock,
    ILogger<NetworkNukeService> logger
) : INetworkNukeService
{
    private const string ActionRecordType = ModerationActionRecord.RecordType;
    private const string ConfirmationKeyPrefix = "moderation:nuke:confirmation:";
    internal const string BanAction = "nuke";
    internal const string RestrictAction = "restrict";

    // The nuke reaches the origin channel only, so a confirmation always states one channel.
    private const int OriginChannelCount = 1;
    private static readonly TimeSpan ConfirmationLifetime = TimeSpan.FromMinutes(2);
    private static readonly int SuperModFloor = ManagementRole.LeadModerator.ToLevel();

    public async Task<Result<NetworkNukeConfirmationDto>> ConfirmAsync(
        Guid originBroadcasterId,
        Guid actorUserId,
        NetworkNukeConfirmationRequest request,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(request.TargetTwitchUserId))
            return Result.Failure<NetworkNukeConfirmationDto>(
                "A target user is required.",
                "VALIDATION_FAILED"
            );
        Result floor = await RequireSuperModAsync(actorUserId, originBroadcasterId, ct);
        if (floor.IsFailure)
            return floor.WithValue<NetworkNukeConfirmationDto>(null!);

        Guid confirmationId = Guid.NewGuid();
        await cache.SetAsync(
            ConfirmationKey(confirmationId),
            new NukeConfirmation(actorUserId, originBroadcasterId, request.TargetTwitchUserId),
            ConfirmationLifetime,
            ct
        );
        return Result.Success(
            new NetworkNukeConfirmationDto(
                confirmationId,
                request.TargetTwitchUserId,
                OriginChannelCount,
                clock.GetUtcNow().UtcDateTime + ConfirmationLifetime
            )
        );
    }

    public async Task<Result<NetworkNukeBatchDto>> NukeAsync(
        Guid originBroadcasterId,
        Guid actorUserId,
        NetworkNukeRequest request,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(request.TargetTwitchUserId))
            return Result.Failure<NetworkNukeBatchDto>(
                "A target user is required.",
                "VALIDATION_FAILED"
            );

        Result originFloor = await RequireSuperModAsync(actorUserId, originBroadcasterId, ct);
        if (originFloor.IsFailure)
            return originFloor.WithValue<NetworkNukeBatchDto>(null!);

        Result confirmed = await SpendConfirmationAsync(
            request.ConfirmationId,
            new NukeConfirmation(actorUserId, originBroadcasterId, request.TargetTwitchUserId),
            ct
        );
        if (confirmed.IsFailure)
            return confirmed.WithValue<NetworkNukeBatchDto>(null!);

        // Refused before the batch exists, so the restrict legs never run against a protected account either.
        Result allowed = await ProtectedAccounts.EnsureNotProtectedAsync(
            db,
            originBroadcasterId,
            AuthEnums.Platform.Twitch,
            request.TargetTwitchUserId,
            "banned",
            ct
        );
        if (allowed.IsFailure)
            return allowed.WithValue<NetworkNukeBatchDto>(null!);

        // Resolve the target's display name up front (best-effort — a viewer the bot has never seen locally
        // stays null) so the batch's audit trail and history show WHO was affected, not a bare Twitch id.
        string? targetDisplayName = await db
            .Users.Where(u => u.TwitchUserId == request.TargetTwitchUserId)
            .Select(u => u.DisplayName)
            .FirstOrDefaultAsync(ct);

        NetworkNukeBatch batch = new()
        {
            OriginBroadcasterId = originBroadcasterId,
            InitiatedByUserId = actorUserId,
            MatchTerm = request.MatchTerm,
            Reason = request.Reason,
            TargetTwitchUserId = request.TargetTwitchUserId,
            TargetDisplayName = targetDisplayName,
            Status = NetworkNukeStatus.Active,
        };
        db.NetworkNukeBatches.Add(batch);
        await db.SaveChangesAsync(ct);

        // Own channel only: every other channel is out of scope by design, so the reason never leaves
        // the origin and a skipped channel never makes the batch partial.
        Result<TwitchBanResult> banned = await twitchModeration.BanUnlessProtectedAsync(
            db,
            originBroadcasterId,
            request.TargetTwitchUserId,
            request.Reason ?? "Network nuke.",
            ct
        );
        int actioned = 0;
        bool bannedBefore = GuardedBan.IsAlreadyBanned(banned);
        bool banFailed = banned.IsFailure && !bannedBefore;
        if (banFailed)
            logger.LogWarning(
                "Network nuke {BatchId}: leg failed in {ChannelId}: {Error}",
                batch.Id,
                originBroadcasterId,
                banned.ErrorMessage
            );
        else
        {
            db.Records.Add(
                LegRecord(
                    originBroadcasterId,
                    actorUserId,
                    batch.Id,
                    new()
                    {
                        Action = BanAction,
                        TargetUserId = request.TargetTwitchUserId,
                        Reason = request.Reason,
                        HeldBefore = bannedBefore,
                    }
                )
            );
            actioned = 1;
        }

        RestrictLegs restricted = await RestrictInOptedInChannelsAsync(
            originBroadcasterId,
            actorUserId,
            batch.Id,
            request.TargetTwitchUserId,
            ct
        );

        batch.ChannelCount = actioned + restricted.Succeeded;
        batch.Status = (banFailed || restricted.AnyFailed) switch
        {
            true => NetworkNukeStatus.Partial,
            false => NetworkNukeStatus.Active,
        };
        await db.SaveChangesAsync(ct);

        await eventBus.PublishAsync(
            new NetworkNukeExecutedEvent
            {
                BroadcasterId = originBroadcasterId,
                BatchId = batch.Id,
                OriginBroadcasterId = originBroadcasterId,
                InitiatedByUserId = actorUserId,
                TargetTwitchUserId = request.TargetTwitchUserId,
                ChannelCount = actioned,
            },
            ct
        );
        return Result.Success(ToDto(batch));
    }

    // Outside the origin the nuke only restricts, and only where the mass-ban planner would act now: the
    // streamer opted in and the channel is not held while live (WP-MOD-06). The reason never travels.
    private async Task<RestrictLegs> RestrictInOptedInChannelsAsync(
        Guid originBroadcasterId,
        Guid actorUserId,
        Guid batchId,
        string targetTwitchUserId,
        CancellationToken ct
    )
    {
        Result<IReadOnlyList<MassBanChannelPlan>> plan = await planner.PlanAsync(
            actorUserId,
            new([], []),
            [targetTwitchUserId],
            ct
        );
        if (plan.IsFailure)
        {
            logger.LogWarning(
                "Network nuke {BatchId}: no restrict leg, the channel plan failed: {Error}",
                batchId,
                plan.ErrorMessage
            );
            return new(0, AnyFailed: true);
        }

        string? originTwitchId = await db
            .Channels.Where(c => c.Id == originBroadcasterId)
            .Select(c => c.TwitchChannelId)
            .FirstOrDefaultAsync(ct);
        int succeeded = 0;
        bool anyFailed = false;
        foreach (
            MassBanChannelPlan held in plan.Value.Where(p =>
                IsHeldByUs(p, originTwitchId, targetTwitchUserId)
            )
        )
        {
            db.Records.Add(
                LegRecord(
                    originBroadcasterId,
                    actorUserId,
                    batchId,
                    new()
                    {
                        Action = RestrictAction,
                        TargetUserId = targetTwitchUserId,
                        ChannelTwitchId = held.Channel.BroadcasterId,
                        HeldBefore = true,
                    }
                )
            );
            succeeded++;
        }
        foreach (
            MassBanChannelPlan channel in plan.Value.Where(p =>
                RestrictsNow(p, originTwitchId)
                && !IsHeldByUs(p, originTwitchId, targetTwitchUserId)
            )
        )
        {
            string channelTwitchId = channel.Channel.BroadcasterId;
            HashSet<string> liftedByHand = await MassBanAccountFacts.LiftedByHandAsync(
                db,
                channelTwitchId,
                [targetTwitchUserId],
                ct
            );
            if (liftedByHand.Count > 0)
                continue;

            // Read before the call: after it the flag can be the nuke's own.
            HashSet<string> restrictedBefore = await MassBanAccountFacts.RestrictedNowAsync(
                db,
                channel.ServedChannel?.Id,
                [targetTwitchUserId],
                ct
            );
            Result<TwitchSuspiciousUserStatus> restricted =
                await twitchModeration.RestrictAsOperatorUnlessProtectedAsync(
                    db,
                    actorUserId,
                    channelTwitchId,
                    targetTwitchUserId,
                    ct
                );
            if (restricted.IsFailure)
            {
                anyFailed = true;
                logger.LogWarning(
                    "Network nuke {BatchId}: restrict failed in {ChannelTwitchId}: {Error}",
                    batchId,
                    channelTwitchId,
                    restricted.ErrorMessage
                );
                continue;
            }
            db.Records.Add(
                LegRecord(
                    originBroadcasterId,
                    actorUserId,
                    batchId,
                    new()
                    {
                        Action = RestrictAction,
                        TargetUserId = targetTwitchUserId,
                        ChannelTwitchId = channelTwitchId,
                        HeldBefore = restrictedBefore.Count > 0,
                    }
                )
            );
            succeeded++;
        }
        return new(succeeded, anyFailed);
    }

    private static bool RestrictsNow(MassBanChannelPlan channel, string? originTwitchId) =>
        channel.Status == MassBanChannelStatus.Banning
        && channel.Channel.BroadcasterId != originTwitchId;

    // Another list or nuke already bans or restricts the account there. The nuke only notes it, so the account is
    // still restricted when that one goes.
    private static bool IsHeldByUs(
        MassBanChannelPlan channel,
        string? originTwitchId,
        string targetTwitchUserId
    ) =>
        channel.Channel.BroadcasterId != originTwitchId
        && channel.HeldByUs.Contains(targetTwitchUserId);

    public async Task<Result<NetworkNukeBatchDto>> RevertAsync(
        Guid actorUserId,
        Guid batchId,
        CancellationToken ct = default
    )
    {
        NetworkNukeBatch? batch = await db.NetworkNukeBatches.FirstOrDefaultAsync(
            b => b.Id == batchId,
            ct
        );
        if (batch is null)
            return Result.Failure<NetworkNukeBatchDto>("Unknown nuke batch.", "NOT_FOUND");
        if (batch.Status == NetworkNukeStatus.Reverted)
            return Result.Failure<NetworkNukeBatchDto>(
                "This batch is already reverted.",
                "VALIDATION_FAILED"
            );

        Result floor = await RequireSuperModAsync(actorUserId, batch.OriginBroadcasterId, ct);
        if (floor.IsFailure)
            return floor.WithValue<NetworkNukeBatchDto>(null!);

        foreach (NetworkNukeLeg leg in await NetworkNukeLegs.OfNukeAsync(db, batch, ct))
            await TakeLegBackAsync(leg, actorUserId, ct);

        batch.Status = NetworkNukeStatus.Reverted;
        batch.RevertedByUserId = actorUserId;
        batch.RevertedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return Result.Success(ToDto(batch));
    }

    private async Task TakeLegBackAsync(NetworkNukeLeg leg, Guid actorUserId, CancellationToken ct)
    {
        bool stays = await IsChannelsOwnAsync(leg, ct) || await HandOverAsync(leg, ct);
        // Saved before the call: Twitch reports the lift at once, and that report is not a lift by hand.
        leg.MarkTakenBack();
        await db.SaveChangesAsync(ct);
        if (stays)
            return;

        if (leg.Data is { Action: RestrictAction, HeldBefore: null })
            logger.LogInformation(
                "Network un-nuke {BatchId}: an old record does not say whether the account was restricted before the nuke; the restriction is lifted",
                leg.Nuke.Id
            );
        Result undone = await UndoLegAsync(leg, actorUserId, ct);
        if (undone.IsSuccess)
            return;
        leg.MarkTakeBackFailed();
        logger.LogWarning(
            "Network un-nuke {BatchId}: leg failed in {ChannelId}: {Error}",
            leg.Nuke.Id,
            leg.Nuke.OriginBroadcasterId,
            undone.ErrorMessage
        );
    }

    // The channel banned or restricted the account before the nuke came, or freed it and did it again since.
    private async Task<bool> IsChannelsOwnAsync(NetworkNukeLeg leg, CancellationToken ct)
    {
        if (leg.Data.HeldBefore == true)
            return true;

        string target = leg.Data.TargetUserId;
        if (leg.Data is { Action: RestrictAction, ChannelTwitchId: { } channelTwitchId })
            return (
                await MassBanLiftedAccounts.FindAsync(db, channelTwitchId, [target], ct)
            ).Contains(target);

        Dictionary<string, DateTime> bannedAt = await MassBanAccountFacts.LastBannedAtAsync(
            db,
            leg.Nuke.OriginBroadcasterId,
            [target],
            ct
        );
        return bannedAt.TryGetValue(target, out DateTime at)
            && at > leg.PlacedAt + MassBanAccountFacts.OwnBanReportDelay;
    }

    // Another nuke or list that still stands holds the account too: it takes over, so taking that one back frees it.
    private async Task<bool> HandOverAsync(NetworkNukeLeg leg, CancellationToken ct) =>
        await HoldOfAsync(leg, ct) is { } hold
        && await MassBanHandOver.ToStandingRequestAsync(db, hold, ct);

    // Null when the bot does not know the Twitch id of the channel.
    private async Task<PlacedHold?> HoldOfAsync(NetworkNukeLeg leg, CancellationToken ct)
    {
        string? channelTwitchId = await NetworkNukeLegs.ChannelTwitchIdAsync(db, leg, ct);
        if (string.IsNullOrEmpty(channelTwitchId))
            return null;

        return new(leg.Nuke.Id, channelTwitchId, leg.Action, leg.Data.TargetUserId, leg.PlacedAt);
    }

    // A restrict leg is lifted with the token of the moderator who placed it; the origin leg is unbanned.
    private async Task<Result> UndoLegAsync(
        NetworkNukeLeg leg,
        Guid actorUserId,
        CancellationToken ct
    )
    {
        string target = leg.Data.TargetUserId;
        if (leg.Data is not { Action: RestrictAction, ChannelTwitchId: { } channelTwitchId })
        {
            if (await HoldOfAsync(leg, ct) is { } ban)
            {
                Result placed = await standing.PlaceAsync(ban, ct);
                if (placed.IsFailure)
                    return placed;
            }
            return await twitchModeration.UnbanUserAsync(leg.Nuke.OriginBroadcasterId, target, ct);
        }

        return await twitchModeration.RemoveSuspiciousStatusAsOperatorAsync(
            leg.Nuke.InitiatedByUserId ?? actorUserId,
            channelTwitchId,
            target,
            ct
        );
    }

    public async Task<Result<PagedList<NetworkNukeBatchDto>>> ListBatchesAsync(
        Guid originBroadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        IQueryable<NetworkNukeBatch> query = db.NetworkNukeBatches.Where(b =>
            b.OriginBroadcasterId == originBroadcasterId
        );
        int total = await query.CountAsync(ct);
        List<NetworkNukeBatch> rows = await query
            .OrderByDescending(b => b.CreatedAt)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);
        return Result.Success(
            new PagedList<NetworkNukeBatchDto>(
                [.. rows.Select(ToDto)],
                pagination.Page,
                pagination.PageSize,
                total
            )
        );
    }

    // A confirmation counts once, and only for the actor, origin and target it was issued for.
    private async Task<Result> SpendConfirmationAsync(
        Guid confirmationId,
        NukeConfirmation expected,
        CancellationToken ct
    )
    {
        string key = ConfirmationKey(confirmationId);
        NukeConfirmation? issued = await cache.GetAsync<NukeConfirmation>(key, ct);
        if (issued != expected)
            return Result.Failure(
                "A network nuke needs a confirmation the server issued for this channel and target.",
                "VALIDATION_FAILED"
            );
        await cache.RemoveAsync(key, ct);
        return Result.Success();
    }

    private static string ConfirmationKey(Guid confirmationId) =>
        $"{ConfirmationKeyPrefix}{confirmationId}";

    private async Task<Result> RequireSuperModAsync(
        Guid actorUserId,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        Result<int> level = await roles.ResolveEffectiveLevelAsync(actorUserId, broadcasterId, ct);
        if (level.IsFailure)
            return level;
        return (level.Value >= SuperModFloor) switch
        {
            true => Result.Success(),
            false => Result.Failure(
                "A network nuke requires the SuperMod tier or above.",
                "FORBIDDEN"
            ),
        };
    }

    // Every leg is recorded on the origin channel; a restrict leg names the channel it acted in.
    private RecordEntity LegRecord(
        Guid originBroadcasterId,
        Guid actorUserId,
        Guid batchId,
        NukeActionData leg
    )
    {
        leg.Origin = "network_nuke";
        leg.OriginChannelId = originBroadcasterId;
        leg.NetworkNukeBatchId = batchId;
        leg.PlacedAt = clock.GetUtcNow().UtcDateTime;
        return new()
        {
            BroadcasterId = originBroadcasterId,
            RecordType = ActionRecordType,
            Data = JsonSerializer.Serialize(leg),
            UserId = actorUserId.ToString(),
        };
    }

    private sealed record RestrictLegs(int Succeeded, bool AnyFailed);

    /// <summary>What a confirmation was issued for; the nuke must match it exactly.</summary>
    internal sealed record NukeConfirmation(
        Guid ActorUserId,
        Guid OriginBroadcasterId,
        string TargetTwitchUserId
    );

    /// <summary>The recorded leg shape — a superset of ModerationService's action data (same JSON reader).</summary>
    internal sealed class NukeActionData
    {
        public string Action { get; set; } = null!;
        public string TargetUserId { get; set; } = null!;
        public string Provider { get; set; } = AuthEnums.Platform.Twitch;
        public string? Reason { get; set; }
        public string? Origin { get; set; }
        public Guid? OriginChannelId { get; set; }
        public Guid? NetworkNukeBatchId { get; set; }

        /// <summary>The Twitch channel a restrict leg acted in; null on the origin ban leg.</summary>
        public string? ChannelTwitchId { get; set; }

        /// <summary>
        /// The account was already banned or restricted here when the nuke came, so a take-back leaves it. Null on a
        /// record from before 2026-12-28: the bot did not look.
        /// </summary>
        public bool? HeldBefore { get; set; }

        /// <summary>The nuke only noted the account and answers now for a ban or restriction it did not place.</summary>
        public bool TookOver { get; set; }

        /// <summary>When the nuke came, or when the ban or restriction it took over was placed.</summary>
        public DateTime? PlacedAt { get; set; }

        /// <summary>The nuke let go of the account here.</summary>
        public bool TakenBack { get; set; }

        /// <summary>The nuke was taken back, but Twitch refused to free the account here.</summary>
        public bool TakeBackFailed { get; set; }

        /// <summary>
        /// Whether the nuke answers for this account. One that was held before is the channel's own or another
        /// request's. After a take-back only a known refusal still counts.
        /// </summary>
        public bool StillHolds(string nukeStatus) =>
            HeldBefore != true
            && !TakenBack
            && (nukeStatus != NetworkNukeStatus.Reverted || TakeBackFailed);
    }

    private static NetworkNukeBatchDto ToDto(NetworkNukeBatch b) =>
        new(
            b.Id,
            b.OriginBroadcasterId,
            b.InitiatedByUserId,
            b.MatchTerm,
            b.Reason,
            b.TargetUserId,
            b.TargetTwitchUserId,
            b.TargetDisplayName,
            b.ChannelCount,
            b.Status,
            b.RevertedByUserId,
            b.RevertedAt,
            b.CreatedAt
        );
}
