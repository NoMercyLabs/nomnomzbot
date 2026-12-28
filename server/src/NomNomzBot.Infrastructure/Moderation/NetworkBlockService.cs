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
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Automation.Entities;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Infrastructure.Moderation.MassBan;
using RecordEntity = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// The network-wide block desk (S-ADMIN-8b) — the most dangerous control in the product, because it acts
/// across EVERY tenant of this deployment at once. Every entry point gates and audits FIRST through
/// <see cref="IPlatformIamService.AuthorizePlatformAsync"/> — the same funnel
/// <see cref="TrustSafetyReviewService"/> uses — and requires a justification. The fan-out itself reuses
/// <see cref="NetworkNukeService"/>'s best-effort, own-token-per-channel shape rather than a second one:
/// each leg is a <c>moderation_action</c> Record carrying <c>Origin="network_block"</c> +
/// <c>NetworkBlockId</c>, so a lift can find and reverse exactly the legs the apply actually touched.
/// </summary>
public sealed class NetworkBlockService(
    IApplicationDbContext db,
    IPlatformIamService iam,
    ITwitchModerationApi twitchModeration,
    ISessionService sessions,
    OwnBanUndo ownBans,
    TimeProvider clock,
    ILogger<NetworkBlockService> logger
) : INetworkBlockService
{
    public async Task<Result<NetworkBlockPreviewDto>> PreviewAsync(
        Guid actingPrincipalId,
        string targetTwitchUserId,
        string justification,
        CancellationToken ct = default
    )
    {
        Result gate = await RequireAsync(
            actingPrincipalId,
            justification,
            $"preview:{targetTwitchUserId}",
            ct
        );
        if (gate.IsFailure)
            return gate.WithValue<NetworkBlockPreviewDto>(null!);

        Result<(User Target, List<NetworkBlockAffectedTenantDto> Tenants)> loaded =
            await LoadTargetAndTenantsAsync(targetTwitchUserId, ct);
        if (loaded.IsFailure)
            return loaded.WithValue<NetworkBlockPreviewDto>(null!);

        (User target, List<NetworkBlockAffectedTenantDto> tenants) = loaded.Value;
        return Result.Success(
            new NetworkBlockPreviewDto(
                target.Id,
                target.TwitchUserId ?? targetTwitchUserId,
                target.DisplayName,
                tenants.Count,
                tenants
            )
        );
    }

    public async Task<Result<NetworkBlockDto>> ApplyAsync(
        Guid actingPrincipalId,
        ApplyNetworkBlockRequest request,
        CancellationToken ct = default
    )
    {
        Result gate = await RequireAsync(
            actingPrincipalId,
            request.Justification,
            $"apply:{request.TargetTwitchUserId}",
            ct
        );
        if (gate.IsFailure)
            return gate.WithValue<NetworkBlockDto>(null!);

        Result<(User Target, List<NetworkBlockAffectedTenantDto> Tenants)> loaded =
            await LoadTargetAndTenantsAsync(request.TargetTwitchUserId, ct);
        if (loaded.IsFailure)
            return loaded.WithValue<NetworkBlockDto>(null!);

        (User target, List<NetworkBlockAffectedTenantDto> tenants) = loaded.Value;

        // The fail-closed guardrail: the operator must be acting on the SAME blast radius they were just
        // shown. If it moved (a new tenant appeared, one disappeared), reject rather than act on stale
        // numbers — the same rule platform-content publish and billing-tier changes use.
        if (tenants.Count != request.ConfirmedTenantCount)
            return Result.Failure<NetworkBlockDto>(
                "The affected-tenant count changed since the last preview. Run preview again.",
                "PREVIEW_STALE"
            );

        // The bot is protected in every channel, so a block on it is refused before anything is written. A
        // streamer is protected in their own channel only; that one leg is refused below.
        ProtectedAccount protectedAccount = await ProtectedAccounts.ClassifyAsync(
            db,
            Guid.Empty,
            AuthEnums.Platform.Twitch,
            request.TargetTwitchUserId,
            ct
        );
        if (protectedAccount == ProtectedAccount.Bot)
            return Result.Failure<NetworkBlockDto>(
                "The bot can't be banned. It is protected from moderation.",
                ProtectedAccounts.BotRefusalCode
            );

        // One enforced block per actor: a repeat apply (a double-click, a retried request) would ban every
        // tenant a second time and leave two rows to lift.
        bool alreadyBlocked = await db.NetworkBlocks.AnyAsync(
            b => b.TargetUserId == target.Id && b.Status != NetworkBlockStatus.Lifted,
            ct
        );
        if (alreadyBlocked)
            return Result.Failure<NetworkBlockDto>(
                "This user is already under a network block. Lift it before applying another.",
                "NETWORK_BLOCK_ACTIVE"
            );

        NetworkBlock block = new()
        {
            TargetUserId = target.Id,
            TargetTwitchUserId = target.TwitchUserId ?? request.TargetTwitchUserId,
            TargetDisplayName = target.DisplayName,
            Reason = request.Reason,
            Justification = request.Justification,
            AppliedByPrincipalId = actingPrincipalId,
            AppliedAt = clock.GetUtcNow().UtcDateTime,
            TenantCount = tenants.Count,
        };
        db.NetworkBlocks.Add(block);
        await db.SaveChangesAsync(ct);

        await EndAccessAsync(block, ct);

        int actioned = 0;
        bool anyFailed = false;
        foreach (NetworkBlockAffectedTenantDto tenant in tenants)
        {
            Result<TwitchBanResult> banned = await twitchModeration.BanUnlessProtectedAsync(
                db,
                tenant.BroadcasterId,
                block.TargetTwitchUserId,
                NetworkBlockLeg.BanReason(block),
                ct
            );
            if (banned.IsFailure)
            {
                anyFailed = true;
                logger.LogWarning(
                    "Network block {BlockId}: leg failed in {ChannelId}: {Error}",
                    block.Id,
                    tenant.BroadcasterId,
                    banned.ErrorMessage
                );
                continue;
            }

            db.Records.Add(NetworkBlockLeg.Create(tenant.BroadcasterId, actingPrincipalId, block));
            actioned++;
        }

        block.ChannelCount = actioned;
        block.Status = anyFailed ? NetworkBlockStatus.Partial : NetworkBlockStatus.Active;
        await db.SaveChangesAsync(ct);

        return Result.Success(ToDto(block, heldChannelCount: 0));
    }

    /// <summary>
    /// Ends every way the blocked user is signed in, before the slow Twitch legs run: each session with its
    /// refresh token and access token, and every API key the user created in any channel.
    /// </summary>
    private async Task EndAccessAsync(NetworkBlock block, CancellationToken ct)
    {
        Result<int> ended = await sessions.RevokeAllForUserAsync(
            block.TargetUserId,
            AuthEnums.RefreshTokenRevokedReason.Admin,
            ct
        );
        if (ended.IsFailure)
            logger.LogWarning(
                "Network block {BlockId}: ending the sessions of {UserId} failed: {Error}",
                block.Id,
                block.TargetUserId,
                ended.ErrorMessage
            );

        List<AutomationApiToken> apiKeys = await db
            .AutomationApiTokens.IgnoreQueryFilters()
            .Where(t =>
                t.CreatedByUserId == block.TargetUserId
                && t.RevokedAt == null
                && t.DeletedAt == null
            )
            .ToListAsync(ct);
        foreach (AutomationApiToken apiKey in apiKeys)
            apiKey.RevokedAt = block.AppliedAt;
        await db.SaveChangesAsync(ct);
    }

    public async Task<Result<NetworkBlockDto>> LiftAsync(
        Guid actingPrincipalId,
        Guid blockId,
        string justification,
        CancellationToken ct = default
    )
    {
        Result gate = await RequireAsync(actingPrincipalId, justification, $"lift:{blockId}", ct);
        if (gate.IsFailure)
            return gate.WithValue<NetworkBlockDto>(null!);

        NetworkBlock? block = await db.NetworkBlocks.FirstOrDefaultAsync(b => b.Id == blockId, ct);
        if (block is null)
            return Result.Failure<NetworkBlockDto>("Unknown network block.", "NOT_FOUND");
        if (block.Status == NetworkBlockStatus.Lifted)
            return Result.Failure<NetworkBlockDto>(
                "This network block is already lifted.",
                "VALIDATION_FAILED"
            );

        // The legs ARE the records carrying the id of a copy — cross-tenant by nature, so the tenant filter
        // is lifted and the soft-delete guard re-applied explicitly.
        List<NetworkBlock> copies = await NetworkBlockRuling.Of(block).CopiesAsync(db, ct);
        List<RecordEntity> legRecords = [];
        foreach (NetworkBlock copy in copies)
            legRecords.AddRange(await NetworkBlockLeg.Of(db, copy).ToListAsync(ct));
        List<IGrouping<Guid, RecordEntity>> legs =
        [
            .. legRecords.GroupBy(leg => leg.BroadcasterId),
        ];

        // The reversal law (as established for the spam-campaign restore): the REAL undo is attempted
        // BEFORE anything is stamped, and the row is only marked fully lifted when every leg actually
        // restores — a partial outcome is recorded honestly, never silently claimed clean.
        // A retry after a partial lift only re-attempts the legs that failed: the restored ones are
        // restored, and un-banning them again is a wasted Helix call at best and a fresh failure at worst
        // (a token revoked since would flip a restored leg back to failed and the lift would never finish).
        HashSet<Guid> pending = PendingLegs(block);
        if (pending.Count > 0)
            legs = [.. legs.Where(leg => pending.Contains(leg.Key))];

        int restored = 0;
        List<Guid> failed = [];
        foreach (IGrouping<Guid, RecordEntity> leg in legs)
        {
            Guid channelId = leg.Key;
            Result<string?> unbanned = await UndoLegAsync(block, leg, ct);
            if (unbanned is { IsSuccess: true, Value: { } holder })
            {
                foreach (RecordEntity record in leg)
                    NetworkBlockLeg.MarkHeld(record, holder);
            }
            else if (unbanned.IsSuccess)
            {
                restored++;
            }
            else
            {
                failed.Add(channelId);
                logger.LogWarning(
                    "Network un-block {BlockId}: leg failed in {ChannelId}: {Error}",
                    block.Id,
                    channelId,
                    unbanned.ErrorMessage
                );
            }
        }

        DateTime attemptedAt = clock.GetUtcNow().UtcDateTime;
        foreach (NetworkBlock copy in copies)
        {
            copy.LiftedByPrincipalId = actingPrincipalId;
            copy.LiftJustification = justification;
            copy.LiftAttemptedAt = attemptedAt;
            copy.RestoredChannelCount += restored;
            copy.LiftFailedChannelIds = string.Join(',', failed);

            // Stamped ONLY when every leg actually restored — a partial lift stays enforced, because this is
            // the network-wide deny gate: it must never say "cleared" while some tenant still shows the
            // actor as actioned and the platform cannot back that claim up.
            if (failed.Count == 0)
            {
                copy.LiftedAt = attemptedAt;
                copy.Status = NetworkBlockStatus.Lifted;
            }
            else
            {
                // Stamped too, so the console shows which legs are still owed instead of an untouched "active".
                copy.Status = NetworkBlockStatus.Partial;
            }
        }

        await db.SaveChangesAsync(ct);
        ILookup<Guid, Guid> held = await NetworkBlockLeg.HeldChannelsAsync(db, ct);
        return Result.Success(ToDto(block, CountHeld(copies, held)));
    }

    // Each copy of a block can have a leg in the same channel.
    private static int CountHeld(IEnumerable<NetworkBlock> copies, ILookup<Guid, Guid> held) =>
        copies.SelectMany(copy => held[copy.Id]).Distinct().Count();

    // A leg that was enforced later is younger than the block.
    private Task<Result<string?>> UndoLegAsync(
        NetworkBlock block,
        IGrouping<Guid, RecordEntity> leg,
        CancellationToken ct
    )
    {
        DateTime recordedAt = leg.Max(record => record.CreatedAt);
        DateTime placedAt = recordedAt > block.AppliedAt ? recordedAt : block.AppliedAt;
        return ownBans.UndoAsync(
            new(leg.Key, AuthEnums.Platform.Twitch, block.TargetTwitchUserId, placedAt),
            () => twitchModeration.UnbanUserAsync(leg.Key, block.TargetTwitchUserId, ct),
            ct
        );
    }

    /// <summary>The legs an earlier lift attempt left un-restored; empty when no attempt has been made.</summary>
    private static HashSet<Guid> PendingLegs(NetworkBlock block) =>
        block
            .LiftFailedChannelIds.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(Guid.Parse)
            .ToHashSet();

    public async Task<Result<IReadOnlyList<NetworkBlockDto>>> ListAsync(
        Guid actingPrincipalId,
        string justification,
        CancellationToken ct = default
    )
    {
        Result gate = await RequireAsync(actingPrincipalId, justification, "list", ct);
        if (gate.IsFailure)
            return gate.WithValue<IReadOnlyList<NetworkBlockDto>>(null!);

        List<NetworkBlock> rows = await db
            .NetworkBlocks.OrderByDescending(b => b.AppliedAt)
            .ThenBy(b => b.Id)
            .ToListAsync(ct);
        ILookup<Guid, Guid> held = await NetworkBlockLeg.HeldChannelsAsync(db, ct);
        return Result.Success<IReadOnlyList<NetworkBlockDto>>([
            .. rows.GroupBy(NetworkBlockRuling.Of)
                .Select(copies => ToDto(copies.First(), CountHeld(copies, held))),
        ]);
    }

    /// <summary>
    /// The real, freshly-computed blast radius: every tenant where the target has a recorded community
    /// standing, or that they own — the exact presence computation the cross-tenant support desk already
    /// uses, never a heuristic guess.
    /// </summary>
    private async Task<
        Result<(User Target, List<NetworkBlockAffectedTenantDto> Tenants)>
    > LoadTargetAndTenantsAsync(string targetTwitchUserId, CancellationToken ct)
    {
        User? target = await db
            .Users.IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.TwitchUserId == targetTwitchUserId, ct);
        if (target is null)
            return Result.Failure<(User, List<NetworkBlockAffectedTenantDto>)>(
                "Unknown target user.",
                "NOT_FOUND"
            );

        HashSet<Guid> broadcasterIds = [];
        List<Guid> standingBroadcasterIds = await db
            .ChannelCommunityStandings.IgnoreQueryFilters()
            .Where(s => s.UserId == target.Id)
            .Select(s => s.BroadcasterId)
            .Distinct()
            .ToListAsync(ct);
        foreach (Guid id in standingBroadcasterIds)
            broadcasterIds.Add(id);
        List<Guid> ownedBroadcasterIds = await db
            .Channels.Where(c => c.OwnerUserId == target.Id)
            .Select(c => c.Id)
            .ToListAsync(ct);
        foreach (Guid id in ownedBroadcasterIds)
            broadcasterIds.Add(id);

        Dictionary<Guid, string> channelNames = await db
            .Channels.IgnoreQueryFilters()
            .OptedIn()
            .Where(c => broadcasterIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        // Opt-in only: a channel that did not turn network blocks on (or has no row) is never listed, so the
        // preview count and the apply fan-out both leave it alone.
        List<NetworkBlockAffectedTenantDto> tenants = channelNames
            .Select(entry => new NetworkBlockAffectedTenantDto(entry.Key, entry.Value))
            .OrderBy(t => t.ChannelName)
            .ToList();

        return Result.Success((target, tenants));
    }

    private async Task<Result> RequireAsync(
        Guid actingPrincipalId,
        string justification,
        string targetResource,
        CancellationToken ct
    )
    {
        if (string.IsNullOrWhiteSpace(justification))
            return Result.Failure(
                "A justification is required for a network-wide block action.",
                "VALIDATION_FAILED"
            );

        Result<bool> allowed = await iam.AuthorizePlatformAsync(
            actingPrincipalId,
            IamPermissionKeys.NetworkBlockManage,
            null,
            false,
            justification,
            ct,
            targetResource
        );
        if (allowed.IsFailure)
            return allowed;
        return allowed.Value switch
        {
            true => Result.Success(),
            false => Result.Failure(
                $"Requires {IamPermissionKeys.NetworkBlockManage}.",
                "FORBIDDEN"
            ),
        };
    }

    private static NetworkBlockDto ToDto(NetworkBlock b, int heldChannelCount) =>
        new(
            b.Id,
            b.TargetUserId,
            b.TargetTwitchUserId,
            b.TargetDisplayName,
            b.Reason,
            b.Justification,
            b.AppliedByPrincipalId,
            b.AppliedAt,
            b.TenantCount,
            b.ChannelCount,
            b.Status,
            b.LiftedByPrincipalId,
            b.LiftJustification,
            b.LiftAttemptedAt,
            b.LiftedAt,
            b.RestoredChannelCount,
            heldChannelCount,
            string.IsNullOrEmpty(b.LiftFailedChannelIds) switch
            {
                true => [],
                false => b.LiftFailedChannelIds.Split(',', StringSplitOptions.RemoveEmptyEntries),
            }
        );
}
