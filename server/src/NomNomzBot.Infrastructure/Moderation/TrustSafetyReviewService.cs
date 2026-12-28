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
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Infrastructure.Moderation.MassBan;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// The platform-wide trust &amp; safety desk (S-ADMIN-8a). Every entry point gates and audits FIRST through
/// <see cref="IPlatformIamService.AuthorizePlatformAsync"/> — the same funnel <c>AdminSupportService</c>
/// uses — naming the acting operator and the detection/actor touched before a single cross-tenant row is
/// read or reversed.
/// </summary>
public sealed class TrustSafetyReviewService(
    IApplicationDbContext db,
    IPlatformIamService iam,
    IModerationService moderation,
    IActingModeratorResolverService actingModerator,
    OwnBanUndo ownBans,
    TimeProvider time
) : ITrustSafetyReviewService
{
    public async Task<Result<IReadOnlyList<CrossTenantAbuseSignalDto>>> GetCrossTenantSignalsAsync(
        Guid actingPrincipalId,
        string justification,
        CancellationToken ct = default
    )
    {
        Result gate = await RequireAsync(
            actingPrincipalId,
            justification,
            "cross-tenant-signals",
            ct
        );
        if (gate.IsFailure)
            return gate.WithValue<IReadOnlyList<CrossTenantAbuseSignalDto>>(null!);

        List<SpamDetection> detections = await db
            .SpamDetections.IgnoreQueryFilters()
            .Where(d => d.DeletedAt == null)
            .ToListAsync(ct);

        List<IGrouping<(string Provider, string SubjectPlatformUserId), SpamDetection>> byActor =
            detections
                .GroupBy(d => (d.Provider, d.SubjectPlatformUserId))
                .Where(g => g.Select(d => d.BroadcasterId).Distinct().Count() >= 2)
                .ToList();

        if (byActor.Count == 0)
            return Result.Success<IReadOnlyList<CrossTenantAbuseSignalDto>>([]);

        List<Guid> broadcasterIds = byActor
            .SelectMany(g => g.Select(d => d.BroadcasterId))
            .Distinct()
            .ToList();
        Dictionary<Guid, string> channelNames = await ChannelNamesAsync(broadcasterIds, ct);

        List<CrossTenantAbuseSignalDto> signals = byActor
            .Select(g =>
            {
                List<SpamDetection> ordered = g.OrderByDescending(d => d.DetectedAt).ToList();
                List<CrossTenantAbuseHitDto> hits = ordered
                    .Select(d => new CrossTenantAbuseHitDto(
                        d.BroadcasterId,
                        channelNames.GetValueOrDefault(d.BroadcasterId, "unknown channel"),
                        d.Id,
                        d.Confidence,
                        d.Outcome,
                        d.Reason,
                        d.DetectedAt
                    ))
                    .ToList();

                return new CrossTenantAbuseSignalDto(
                    g.Key.Provider,
                    g.Key.SubjectPlatformUserId,
                    ordered[0].SubjectDisplayName,
                    hits.Select(h => h.BroadcasterId).Distinct().Count(),
                    hits.Count,
                    hits
                );
            })
            .OrderByDescending(s => s.TenantCount)
            .ThenByDescending(s => s.DetectionCount)
            .ToList();

        return Result.Success<IReadOnlyList<CrossTenantAbuseSignalDto>>(signals);
    }

    public async Task<Result<PagedList<TrustSafetyReviewItemDto>>> GetReviewQueueAsync(
        Guid actingPrincipalId,
        string justification,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        Result gate = await RequireAsync(actingPrincipalId, justification, "review-queue", ct);
        if (gate.IsFailure)
            return gate.WithValue<PagedList<TrustSafetyReviewItemDto>>(null!);

        // The queue is what still awaits a verdict: a confirmed or overturned action is reviewed, and a
        // queue that kept listing it would never empty.
        IQueryable<SpamDetection> automatic = AutomaticActionRows()
            .Where(d => d.ConfirmedAt == null && d.OverturnedAt == null);

        int total = await automatic.CountAsync(ct);
        List<SpamDetection> page = await automatic
            .OrderByDescending(d => d.DetectedAt)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);

        Dictionary<Guid, string> channelNames = await ChannelNamesAsync(
            page.Select(d => d.BroadcasterId).Distinct().ToList(),
            ct
        );

        List<TrustSafetyReviewItemDto> items = page.Select(d =>
                ToReviewItem(d, channelNames.GetValueOrDefault(d.BroadcasterId, "unknown channel"))
            )
            .ToList();

        return Result.Success(
            new PagedList<TrustSafetyReviewItemDto>(
                items,
                pagination.Page,
                pagination.PageSize,
                total
            )
        );
    }

    public async Task<Result> ConfirmAsync(
        Guid actingPrincipalId,
        Guid detectionId,
        string justification,
        CancellationToken ct = default
    )
    {
        Result gate = await RequireAsync(
            actingPrincipalId,
            justification,
            $"confirm:{detectionId}",
            ct
        );
        if (gate.IsFailure)
            return gate;

        SpamDetection? detection = await AutomaticActionRows()
            .FirstOrDefaultAsync(d => d.Id == detectionId, ct);
        if (detection is null)
            return Result.Failure("No pending automatic action with that id.", "NOT_FOUND");
        if (detection.OverturnedAt is not null)
            return Result.Failure("Already overturned; nothing to confirm.", "VALIDATION_FAILED");
        if (detection.ConfirmedAt is not null)
            return Result.Failure("Already confirmed.", "VALIDATION_FAILED");

        DateTime now = time.GetUtcNow().UtcDateTime;
        detection.ConfirmedAt = now;
        detection.ConfirmedByUserId = actingPrincipalId;
        await CurateSignatureAsync(detection.Skeleton, now, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    /// <summary>
    /// The runtime effect of a confirmation: a platform operator's verdict is curation (spam-defense.md §4),
    /// so the detection's skeleton becomes a corpus signature that acts in every channel of this instance,
    /// skipping quarantine. A signature a moderator withdrew as wrong is not resurrected by it.
    /// </summary>
    private async Task CurateSignatureAsync(string skeleton, DateTime now, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(skeleton))
            return;

        SpamSignature? existing = await db
            .SpamSignatures.IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.Kind == SignatureKind.Skeleton && s.Value == skeleton, ct);
        if (existing is null)
        {
            db.SpamSignatures.Add(
                new SpamSignature
                {
                    Kind = SignatureKind.Skeleton,
                    Value = skeleton,
                    Source = SignatureSource.Curated,
                    IsQuarantined = false,
                    Corroborations = 1,
                    FirstSeenAt = now,
                    LastConfirmedAt = now,
                }
            );
            return;
        }

        if (existing.WithdrawnAt is not null)
            return;

        existing.DeletedAt = null;
        existing.Source = SignatureSource.Curated;
        existing.IsQuarantined = false;
        existing.Corroborations++;
        existing.LastConfirmedAt = now;
    }

    public async Task<Result<TrustSafetyOverturnDto>> OverturnAsync(
        Guid actingPrincipalId,
        Guid detectionId,
        string justification,
        CancellationToken ct = default
    )
    {
        Result gate = await RequireAsync(
            actingPrincipalId,
            justification,
            $"overturn:{detectionId}",
            ct
        );
        if (gate.IsFailure)
            return gate.WithValue<TrustSafetyOverturnDto>(null!);

        SpamDetection? detection = await AutomaticActionRows()
            .FirstOrDefaultAsync(d => d.Id == detectionId, ct);
        if (detection is null)
            return Result.Failure<TrustSafetyOverturnDto>(
                "No pending automatic action with that id.",
                "NOT_FOUND"
            );
        if (detection.OverturnedAt is not null)
            return Result.Failure<TrustSafetyOverturnDto>(
                "Already overturned.",
                "VALIDATION_FAILED"
            );

        bool channelExists = await db.Channels.AnyAsync(c => c.Id == detection.BroadcasterId, ct);
        if (!channelExists)
            return Result.Failure<TrustSafetyOverturnDto>(
                "The channel that took this action no longer exists.",
                "NOT_FOUND"
            );

        // The undo is signed by the identity the automatic action was signed with: the owner on a signed-up
        // channel, the bot's acting moderator on one that never signed up (its owner is a stub with no token).
        OwnBan ban = OwnBan.Of(detection);
        Result<string?> reversal = await ownBans.UndoAsync(
            ban,
            () => UnbanAsActingModeratorAsync(detection, actingPrincipalId, ct),
            ct
        );
        if (reversal.IsFailure)
            return Result.Failure<TrustSafetyOverturnDto>(
                $"Could not reverse the automatic action: {reversal.ErrorMessage}",
                "REVERSAL_FAILED"
            );

        detection.OverturnedAt = time.GetUtcNow().UtcDateTime;
        detection.OverturnedByUserId = actingPrincipalId;
        TrustSafetyOverturnDto answer = new(reversal.Value);
        if (reversal.Value is { } holder)
        {
            Result recorded = await ownBans.RecordKeptAsync(ban, holder, actingPrincipalId, ct);
            return recorded.WithValue(answer);
        }
        await db.SaveChangesAsync(ct);
        return Result.Success(answer);
    }

    // Attempted BEFORE anything on the row is stamped: a failed unban must leave the detection exactly as it
    // was, never claiming a reversal the platform could not actually make.
    private async Task<Result> UnbanAsActingModeratorAsync(
        SpamDetection detection,
        Guid actingPrincipalId,
        CancellationToken ct
    )
    {
        Result<ActingModerator> acting = await actingModerator.ResolveAsync(
            detection.BroadcasterId,
            ct
        );
        if (acting.IsFailure)
            return acting;

        return await moderation.UnbanAsync(
            detection.BroadcasterId.ToString(),
            acting.Value.OperatorUserId,
            detection.SubjectPlatformUserId,
            actingPrincipalId.ToString(),
            ct
        );
    }

    /// <summary>
    /// The automatic-account-action universe this desk reviews: enforcement (not dry run) that escalated
    /// to the account, not merely a message deletion or a flag.
    /// </summary>
    private IQueryable<SpamDetection> AutomaticActionRows() =>
        db
            .SpamDetections.IgnoreQueryFilters()
            .Where(d =>
                d.DeletedAt == null && !d.WasDryRun && d.Outcome == SpamOutcome.DeleteAndEscalate
            );

    private static TrustSafetyReviewItemDto ToReviewItem(SpamDetection d, string channelName) =>
        new(
            d.Id,
            d.BroadcasterId,
            channelName,
            d.SubjectPlatformUserId,
            d.SubjectDisplayName,
            d.Provider,
            d.MessageText,
            d.Signals,
            d.Confidence,
            d.Outcome,
            d.Reason,
            d.DetectedAt,
            d.ConfirmedAt,
            d.ConfirmedByUserId,
            d.OverturnedAt,
            d.OverturnedByUserId,
            ReversalPreviewFor(d, channelName)
        );

    private static string ReversalPreviewFor(SpamDetection d, string channelName) =>
        (d.OverturnedAt is not null) switch
        {
            true => "Already reversed.",
            false =>
                $"Removes the automatic Twitch timeout issued against {d.SubjectDisplayName} in {channelName}.",
        };

    private async Task<Dictionary<Guid, string>> ChannelNamesAsync(
        List<Guid> broadcasterIds,
        CancellationToken ct
    ) =>
        await db
            .Channels.IgnoreQueryFilters()
            .Where(c => broadcasterIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);

    private async Task<Result> RequireAsync(
        Guid actingPrincipalId,
        string justification,
        string targetResource,
        CancellationToken ct
    )
    {
        if (string.IsNullOrWhiteSpace(justification))
            return Result.Failure(
                "A justification is required for a cross-tenant trust & safety action.",
                "VALIDATION_FAILED"
            );

        Result<bool> allowed = await iam.AuthorizePlatformAsync(
            actingPrincipalId,
            IamPermissionKeys.TrustSafetyReview,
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
                $"Requires {IamPermissionKeys.TrustSafetyReview}.",
                "FORBIDDEN"
            ),
        };
    }
}
