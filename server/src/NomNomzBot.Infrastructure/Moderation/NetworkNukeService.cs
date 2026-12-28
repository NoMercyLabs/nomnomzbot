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
    TimeProvider clock,
    ILogger<NetworkNukeService> logger
) : INetworkNukeService
{
    private const string ActionRecordType = ModerationActionRecord.RecordType;
    private const string ConfirmationKeyPrefix = "moderation:nuke:confirmation:";
    private const string BanAction = "nuke";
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
        if (banned.IsFailure)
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
        batch.Status = (banned.IsFailure || restricted.AnyFailed) switch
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
            MassBanChannelPlan channel in plan.Value.Where(p => RestrictsNow(p, originTwitchId))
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

        // The legs ARE the records carrying this batch id — cross-tenant by nature, so the tenant
        // filter is lifted and the soft-delete guard re-applied explicitly.
        string batchMarker = batch.Id.ToString();
        List<RecordEntity> legs = await db
            .Records.IgnoreQueryFilters()
            .Where(r =>
                r.RecordType == ActionRecordType
                && r.DeletedAt == null
                && r.Data.Contains(batchMarker)
            )
            .ToListAsync(ct);

        foreach (RecordEntity leg in legs)
        {
            Result undone = await UndoLegAsync(batch, leg, actorUserId, ct);
            if (undone.IsSuccess)
                continue;
            MarkTakeBackFailed(leg);
            logger.LogWarning(
                "Network un-nuke {BatchId}: leg failed in {ChannelId}: {Error}",
                batch.Id,
                leg.BroadcasterId,
                undone.ErrorMessage
            );
        }

        batch.Status = NetworkNukeStatus.Reverted;
        batch.RevertedByUserId = actorUserId;
        batch.RevertedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return Result.Success(ToDto(batch));
    }

    // The caller saves, so the mark and the end of the nuke land together.
    private static void MarkTakeBackFailed(RecordEntity leg)
    {
        if (JsonSerializer.Deserialize<NukeActionData>(leg.Data) is not { } data)
            return;
        data.TakeBackFailed = true;
        leg.Data = JsonSerializer.Serialize(data);
    }

    // A restrict leg is lifted with the token of the moderator who placed it; the origin leg is unbanned.
    private async Task<Result> UndoLegAsync(
        NetworkNukeBatch batch,
        RecordEntity leg,
        Guid actorUserId,
        CancellationToken ct
    )
    {
        string target = batch.TargetTwitchUserId ?? "";
        NukeActionData? data = JsonSerializer.Deserialize<NukeActionData>(leg.Data);
        if (data is not { Action: RestrictAction, ChannelTwitchId: { } channelTwitchId })
            return await twitchModeration.UnbanUserAsync(leg.BroadcasterId, target, ct);

        return await twitchModeration.RemoveSuspiciousStatusAsOperatorAsync(
            batch.InitiatedByUserId ?? actorUserId,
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
    private static RecordEntity LegRecord(
        Guid originBroadcasterId,
        Guid actorUserId,
        Guid batchId,
        NukeActionData leg
    )
    {
        leg.Origin = "network_nuke";
        leg.OriginChannelId = originBroadcasterId;
        leg.NetworkNukeBatchId = batchId;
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

        /// <summary>The nuke was taken back, but Twitch refused to free the account here.</summary>
        public bool TakeBackFailed { get; set; }

        /// <summary>
        /// Whether the nuke still answers for this account. After a take-back only a known refusal does: any other
        /// ban or restriction is the channel's own.
        /// </summary>
        public bool StillHolds(string nukeStatus) =>
            nukeStatus != NetworkNukeStatus.Reverted || TakeBackFailed;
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
