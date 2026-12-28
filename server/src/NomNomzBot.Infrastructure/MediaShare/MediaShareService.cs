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
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.MediaShare.Dtos;
using NomNomzBot.Application.MediaShare.Services;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.MediaShare.Entities;
using NomNomzBot.Domain.MediaShare.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.MediaShare;

/// <summary>
/// <see cref="IMediaShareService"/> (media-share.md §3). The viewer clip/video queue: safe-by-default
/// approval, a closed source set, a hard duration cap, optional entry cost + eligibility, FIFO play order
/// with mod control. Distinct from music song-requests.
/// </summary>
public sealed class MediaShareService : IMediaShareService
{
    private readonly IApplicationDbContext _db;
    private readonly IMediaSourceResolver _resolver;
    private readonly ICurrencyAccountService _accounts;
    private readonly IEventBus _eventBus;
    private readonly TimeProvider _clock;

    public MediaShareService(
        IApplicationDbContext db,
        IMediaSourceResolver resolver,
        ICurrencyAccountService accounts,
        IEventBus eventBus,
        TimeProvider clock
    )
    {
        _db = db;
        _resolver = resolver;
        _accounts = accounts;
        _eventBus = eventBus;
        _clock = clock;
    }

    public async Task<Result<MediaShareRequestDto>> SubmitAsync(
        Guid broadcasterId,
        Guid requesterUserId,
        SubmitMediaRequest request,
        CancellationToken ct = default,
        string requesterPlatform = AuthEnums.Platform.Twitch
    )
    {
        Guid mainChannelId = await ConfigOwner.ResolveAsync(_db, broadcasterId, ct);
        MediaShareConfig config =
            await _db
                .MediaShareConfigs.AsNoTracking()
                .FirstOrDefaultAsync(c => c.BroadcasterId == mainChannelId, ct)
            ?? new() { BroadcasterId = mainChannelId };
        if (!config.IsEnabled)
            return Result.Failure<MediaShareRequestDto>(
                "Media share is not enabled on this channel.",
                "DISABLED"
            );

        Result<ResolvedMedia> resolved = await _resolver.ResolveAsync(
            request.Url,
            config.AllowTwitchClips,
            config.AllowYouTube,
            ct
        );
        if (resolved.IsFailure)
            return Result.Failure<MediaShareRequestDto>(resolved.ErrorMessage!, resolved.ErrorCode);

        ResolvedMedia media = resolved.Value;
        // Who is a subscriber is known per platform, so that check asks the channel the viewer typed in.
        Result eligibility = await CheckEligibilityAsync(
            broadcasterId,
            requesterUserId,
            config.EligibilityJson,
            ct
        );
        if (eligibility.IsFailure)
            return Result.Failure<MediaShareRequestDto>(
                eligibility.ErrorMessage!,
                eligibility.ErrorCode
            );

        DateTime now = _clock.GetUtcNow().UtcDateTime;
        bool autoApproved = !config.RequireApproval || request.ApproveWithoutReview;
        MediaShareRequest entity = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = mainChannelId,
            RequesterUserId = requesterUserId,
            RequesterTwitchUserId = HashViewer(requesterUserId),
            Provider = requesterPlatform,
            SourceType = media.SourceType,
            SourceUrl = request.Url.Trim(),
            MediaRef = media.MediaRef,
            Title = media.Title,
            DurationSeconds = media.DurationSeconds,
            ThumbnailUrl = media.ThumbnailUrl,
            Status = autoApproved ? MediaShareStatus.Approved : MediaShareStatus.Pending,
            RequestedAt = now,
            DecidedAt = autoApproved ? now : null,
        };
        Result<MediaShareRequest> queued = await _accounts.InOneStepAsync(
            token => PayAndQueueAsync(entity, token),
            ct
        );
        if (queued.IsFailure)
            return Result.Failure<MediaShareRequestDto>(queued.ErrorMessage, queued.ErrorCode);

        await _eventBus.PublishAsync(
            new MediaShareSubmittedEvent
            {
                BroadcasterId = mainChannelId,
                RequestId = entity.Id,
                RequesterUserId = requesterUserId,
                SourceType = entity.SourceType,
                AutoApproved = autoApproved,
                OccurredAt = now,
            },
            ct
        );
        if (autoApproved)
            await PublishPlaybackAsync(
                mainChannelId,
                entity.Id,
                MediaShareStatus.Approved,
                now,
                ct
            );

        return Result.Success(await ToDtoAsync(entity, ct));
    }

    /// <summary>
    /// The debit and the request, inside one points step. The settings row is taken first, so the limits see
    /// every request made before this one.
    /// </summary>
    private async Task<Result<MediaShareRequest>> PayAndQueueAsync(
        MediaShareRequest entity,
        CancellationToken ct
    )
    {
        int taken = await _db
            .MediaShareConfigs.Where(c => c.BroadcasterId == entity.BroadcasterId && c.IsEnabled)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.IsEnabled, true), ct);
        if (taken == 0)
            return Result.Failure<MediaShareRequest>(
                "Media share is not enabled on this channel.",
                "DISABLED"
            );

        MediaShareConfig config = await _db
            .MediaShareConfigs.AsNoTracking()
            .FirstAsync(c => c.BroadcasterId == entity.BroadcasterId, ct);
        Result limits = await CheckLimitsAsync(config, entity, ct);
        if (limits.IsFailure)
            return Result.Failure<MediaShareRequest>(limits.ErrorMessage, limits.ErrorCode);

        if (config.EntryCost is > 0)
        {
            // The refund on reject or skip names the same request id.
            Result<CurrencyLedgerEntryDto> debit = await _accounts.PostLedgerEntryAsync(
                entity.BroadcasterId,
                new(
                    entity.RequesterUserId,
                    -config.EntryCost.Value,
                    nameof(CurrencyEntryType.SpendMedia),
                    nameof(CurrencyLedgerSourceType.MediaShare),
                    SourceId: entity.Id,
                    EventId: null,
                    Reason: "Media share entry",
                    ActorUserId: null,
                    IdempotencyKey: $"media-entry:{entity.Id}"
                ),
                ct
            );
            if (debit.IsFailure)
                return Result.Failure<MediaShareRequest>(debit.ErrorMessage, debit.ErrorCode);
            entity.EntryCostLedgerEntryId = debit.Value.Id;
        }

        if (entity.Status == MediaShareStatus.Approved)
            entity.QueuePosition = await NextQueuePositionAsync(entity.BroadcasterId, ct);
        _db.MediaShareRequests.Add(entity);
        await _db.SaveChangesAsync(ct);
        return Result.Success(entity);
    }

    /// <summary>The longest clip, the wait between two requests of one viewer, and the length of the queue.</summary>
    private async Task<Result> CheckLimitsAsync(
        MediaShareConfig config,
        MediaShareRequest entity,
        CancellationToken ct
    )
    {
        if (entity.DurationSeconds > config.MaxDurationSeconds)
            return Result.Failure(
                $"That clip is {entity.DurationSeconds}s — the limit is {config.MaxDurationSeconds}s.",
                "DURATION_EXCEEDED"
            );

        IQueryable<MediaShareRequest> requests = _db
            .MediaShareRequests.AsNoTracking()
            .Where(r => r.BroadcasterId == entity.BroadcasterId);
        if (config.PerUserCooldownSeconds > 0)
        {
            DateTime? lastAt = await requests
                .Where(r => r.RequesterUserId == entity.RequesterUserId)
                .MaxAsync(r => (DateTime?)r.RequestedAt, ct);
            if (
                lastAt is { } last
                && (entity.RequestedAt - last).TotalSeconds < config.PerUserCooldownSeconds
            )
                return Result.Failure(
                    "You're submitting too fast — wait a moment before the next one.",
                    "COOLDOWN"
                );
        }

        int liveCount = await requests.CountAsync(
            r =>
                r.Status == MediaShareStatus.Pending
                || r.Status == MediaShareStatus.Approved
                || r.Status == MediaShareStatus.Playing,
            ct
        );
        return (liveCount >= config.MaxQueueLength) switch
        {
            true => Result.Failure(
                "The media queue is full — try again after some items play.",
                "QUEUE_FULL"
            ),
            false => Result.Success(),
        };
    }

    public async Task<Result<MediaShareRequestDto>> ApproveAsync(
        Guid broadcasterId,
        Guid requestId,
        Guid moderatorUserId,
        CancellationToken ct = default
    )
    {
        MediaShareRequest? entity = await FindAsync(broadcasterId, requestId, ct);
        if (entity is null)
            return Result.Failure<MediaShareRequestDto>("Media request not found.", "NOT_FOUND");
        if (entity.Status != MediaShareStatus.Pending)
            return Result.Failure<MediaShareRequestDto>(
                "Only a pending request can be approved.",
                "VALIDATION_FAILED"
            );

        DateTime now = _clock.GetUtcNow().UtcDateTime;
        entity.Status = MediaShareStatus.Approved;
        entity.QueuePosition = await NextQueuePositionAsync(broadcasterId, ct);
        entity.DecidedAt = now;
        entity.DecidedByUserId = moderatorUserId;
        await _db.SaveChangesAsync(ct);

        await PublishPlaybackAsync(broadcasterId, entity.Id, MediaShareStatus.Approved, now, ct);
        return Result.Success(await ToDtoAsync(entity, ct));
    }

    public async Task<Result<MediaShareRequestDto>> RejectAsync(
        Guid broadcasterId,
        Guid requestId,
        Guid moderatorUserId,
        CancellationToken ct = default
    )
    {
        MediaShareRequest? entity = await FindAsync(broadcasterId, requestId, ct);
        if (entity is null)
            return Result.Failure<MediaShareRequestDto>("Media request not found.", "NOT_FOUND");
        if (entity.Status == MediaShareStatus.Rejected)
            return Result.Failure<MediaShareRequestDto>(
                "That request is already resolved.",
                "VALIDATION_FAILED"
            );

        // A played item was delivered. A skipped one still holding its reference is owed a refund.
        DateTime now = _clock.GetUtcNow().UtcDateTime;
        bool wasDelivered = entity.Status == MediaShareStatus.Played;
        entity.Status = MediaShareStatus.Rejected;
        entity.QueuePosition = null;
        entity.DecidedAt = now;
        entity.DecidedByUserId = moderatorUserId;
        if (wasDelivered)
            await _db.SaveChangesAsync(ct);
        else
            await SaveAndRefundAsync(entity, ct);
        return Result.Success(await ToDtoAsync(entity, ct));
    }

    public async Task<Result<MediaShareRequestDto>> SkipAsync(
        Guid broadcasterId,
        Guid requestId,
        CancellationToken ct = default
    )
    {
        MediaShareRequest? entity = await FindAsync(broadcasterId, requestId, ct);
        if (entity is null)
            return Result.Failure<MediaShareRequestDto>("Media request not found.", "NOT_FOUND");
        if (entity.Status is not (MediaShareStatus.Approved or MediaShareStatus.Playing))
            return Result.Failure<MediaShareRequestDto>(
                "Only an approved or playing item can be skipped.",
                "VALIDATION_FAILED"
            );

        DateTime now = _clock.GetUtcNow().UtcDateTime;
        entity.Status = MediaShareStatus.Skipped;
        entity.QueuePosition = null;
        await SaveAndRefundAsync(entity, ct);

        await PublishPlaybackAsync(broadcasterId, entity.Id, MediaShareStatus.Skipped, now, ct);
        return Result.Success(await ToDtoAsync(entity, ct));
    }

    public async Task<Result<MediaShareRequestDto>> ReorderAsync(
        Guid broadcasterId,
        Guid requestId,
        int newPosition,
        CancellationToken ct = default
    )
    {
        if (newPosition < 1)
            return Result.Failure<MediaShareRequestDto>(
                "Position must be 1 or greater.",
                "VALIDATION_FAILED"
            );

        List<MediaShareRequest> approved = await _db
            .MediaShareRequests.Where(r =>
                r.BroadcasterId == broadcasterId && r.Status == MediaShareStatus.Approved
            )
            .OrderBy(r => r.QueuePosition)
            .ThenBy(r => r.RequestedAt)
            .ToListAsync(ct);

        MediaShareRequest? target = approved.FirstOrDefault(r => r.Id == requestId);
        if (target is null)
            return Result.Failure<MediaShareRequestDto>(
                "That approved item is not in the queue.",
                "NOT_FOUND"
            );

        approved.Remove(target);
        int insertAt = Math.Min(newPosition - 1, approved.Count);
        approved.Insert(insertAt, target);

        // Renumber contiguously from 1 so the play order is stable and gap-free.
        for (int i = 0; i < approved.Count; i++)
            approved[i].QueuePosition = i + 1;
        await _db.SaveChangesAsync(ct);
        return Result.Success(await ToDtoAsync(target, ct));
    }

    public async Task<Result<MediaShareRequestDto>> ReplayAsync(
        Guid broadcasterId,
        Guid requestId,
        CancellationToken ct = default
    )
    {
        MediaShareRequest? entity = await FindAsync(broadcasterId, requestId, ct);
        if (entity is null)
            return Result.Failure<MediaShareRequestDto>("Media request not found.", "NOT_FOUND");
        if (entity.Status is not (MediaShareStatus.Played or MediaShareStatus.Skipped))
            return Result.Failure<MediaShareRequestDto>(
                "Only a played or skipped item can be replayed.",
                "VALIDATION_FAILED"
            );

        DateTime now = _clock.GetUtcNow().UtcDateTime;
        entity.Status = MediaShareStatus.Approved;
        entity.QueuePosition = null;
        await _db.SaveChangesAsync(ct);

        // The event can start the item at once, so it goes out only after the item holds its first place.
        Result<MediaShareRequestDto> placed = await ReorderAsync(broadcasterId, entity.Id, 1, ct);
        if (placed.IsSuccess)
            await PublishPlaybackAsync(
                broadcasterId,
                entity.Id,
                MediaShareStatus.Approved,
                now,
                ct
            );
        return placed;
    }

    public async Task<Result<PagedList<MediaShareRequestDto>>> GetQueueAsync(
        Guid broadcasterId,
        MediaShareFilter filter,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        IQueryable<MediaShareRequest> query = _db
            .MediaShareRequests.AsNoTracking()
            .Where(r => r.BroadcasterId == broadcasterId);
        if (!string.IsNullOrWhiteSpace(filter.Status))
            query = query.Where(r => r.Status == filter.Status);

        // Unfinished items first in play order, then the history newest first, so a new item is always on page 1.
        // Pending items go oldest first; every other row gets the same time there and falls to the last key.
        DateTime now = _clock.GetUtcNow().UtcDateTime;
        query = query
            .OrderByDescending(row => row.Status == MediaShareStatus.Playing)
            .ThenByDescending(row => row.Status == MediaShareStatus.Approved)
            .ThenByDescending(row => row.Status == MediaShareStatus.Pending)
            .ThenBy(row => row.QueuePosition ?? int.MaxValue)
            .ThenBy(row => row.Status == MediaShareStatus.Pending ? row.RequestedAt : now)
            .ThenByDescending(row => row.RequestedAt);

        int total = await query.CountAsync(ct);
        List<MediaShareRequest> rows = await query
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);

        Guid[] requesterIds = [.. rows.Select(r => r.RequesterUserId).Distinct()];
        Dictionary<Guid, User> requesters = await _db
            .Users.Where(u => requesterIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, ct);

        return Result.Success(
            new PagedList<MediaShareRequestDto>(
                [.. rows.Select(r => ToDto(r, requesters.GetValueOrDefault(r.RequesterUserId)))],
                pagination.Page,
                pagination.PageSize,
                total
            )
        );
    }

    public async Task<Result<MediaShareRequestDto?>> GetNextAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        // If something is already playing, that IS the current item — don't advance past it.
        MediaShareRequest? playing = await _db.MediaShareRequests.FirstOrDefaultAsync(
            r => r.BroadcasterId == broadcasterId && r.Status == MediaShareStatus.Playing,
            ct
        );
        if (playing is not null)
            return Result.Success<MediaShareRequestDto?>(await ToDtoAsync(playing, ct));

        MediaShareRequest? next = await _db
            .MediaShareRequests.Where(r =>
                r.BroadcasterId == broadcasterId && r.Status == MediaShareStatus.Approved
            )
            .OrderBy(r => r.QueuePosition ?? int.MaxValue)
            .ThenBy(r => r.RequestedAt)
            .FirstOrDefaultAsync(ct);
        if (next is null)
            return Result.Success<MediaShareRequestDto?>(null);

        DateTime now = _clock.GetUtcNow().UtcDateTime;
        next.Status = MediaShareStatus.Playing;
        await _db.SaveChangesAsync(ct);

        await PublishPlaybackAsync(broadcasterId, next.Id, MediaShareStatus.Playing, now, ct);
        return Result.Success<MediaShareRequestDto?>(await ToDtoAsync(next, ct));
    }

    public async Task<Result<MediaShareRequestDto>> MarkPlayedAsync(
        Guid broadcasterId,
        Guid requestId,
        CancellationToken ct = default
    )
    {
        MediaShareRequest? entity = await FindAsync(broadcasterId, requestId, ct);
        if (entity is null)
            return Result.Failure<MediaShareRequestDto>("Media request not found.", "NOT_FOUND");
        if (entity.Status is not (MediaShareStatus.Playing or MediaShareStatus.Approved))
            return Result.Failure<MediaShareRequestDto>(
                "Only a playing item can be marked played.",
                "VALIDATION_FAILED"
            );

        DateTime now = _clock.GetUtcNow().UtcDateTime;
        entity.Status = MediaShareStatus.Played;
        entity.QueuePosition = null;
        await _db.SaveChangesAsync(ct);

        await PublishPlaybackAsync(broadcasterId, entity.Id, MediaShareStatus.Played, now, ct);
        return Result.Success(await ToDtoAsync(entity, ct));
    }

    public async Task<Result<MediaShareConfigDto>> GetConfigAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        MediaShareConfig? config = await _db
            .MediaShareConfigs.AsNoTracking()
            .FirstOrDefaultAsync(c => c.BroadcasterId == broadcasterId, ct);
        return Result.Success(ToConfigDto(config ?? new() { BroadcasterId = broadcasterId }));
    }

    public async Task<Result<MediaShareConfigDto>> UpdateConfigAsync(
        Guid broadcasterId,
        UpdateMediaShareConfigRequest request,
        CancellationToken ct = default
    )
    {
        if (request.MaxDurationSeconds < 1)
            return Result.Failure<MediaShareConfigDto>(
                "MaxDurationSeconds must be at least 1.",
                "VALIDATION_FAILED"
            );
        if (request.MaxQueueLength < 1)
            return Result.Failure<MediaShareConfigDto>(
                "MaxQueueLength must be at least 1.",
                "VALIDATION_FAILED"
            );
        if (request.PerUserCooldownSeconds < 0)
            return Result.Failure<MediaShareConfigDto>(
                "PerUserCooldownSeconds cannot be negative.",
                "VALIDATION_FAILED"
            );
        if (request.EntryCost is < 0)
            return Result.Failure<MediaShareConfigDto>(
                "EntryCost cannot be negative.",
                "VALIDATION_FAILED"
            );

        if (
            !string.IsNullOrWhiteSpace(request.EligibilityJson)
            && !IsValidJson(request.EligibilityJson)
        )
            return Result.Failure<MediaShareConfigDto>(
                "EligibilityJson must be valid JSON.",
                "VALIDATION_FAILED"
            );

        MediaShareConfig? config = await _db.MediaShareConfigs.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId,
            ct
        );
        // Only a new price is refused: an unchanged one must not block saving the other settings.
        if (
            request.EntryCost is > 0
            && request.EntryCost != config?.EntryCost
            && !await _db.CurrencyConfigs.AnyAsync(
                c => c.BroadcasterId == broadcasterId && c.IsEnabled,
                ct
            )
        )
            return Result.Failure<MediaShareConfigDto>(
                "Switch the channel's currency on before you set a price for sharing media.",
                "CURRENCY_DISABLED"
            );

        if (config is null)
        {
            config = new() { BroadcasterId = broadcasterId };
            await _db.MediaShareConfigs.AddAsync(config, ct);
        }

        config.IsEnabled = request.IsEnabled;
        config.RequireApproval = request.RequireApproval;
        config.AllowTwitchClips = request.AllowTwitchClips;
        config.AllowYouTube = request.AllowYouTube;
        config.MaxDurationSeconds = request.MaxDurationSeconds;
        config.EntryCost = request.EntryCost is > 0 ? request.EntryCost : null;
        config.MaxQueueLength = request.MaxQueueLength;
        config.PerUserCooldownSeconds = request.PerUserCooldownSeconds;
        if (request.EligibilityJson is not null)
            config.EligibilityJson = string.IsNullOrWhiteSpace(request.EligibilityJson) switch
            {
                true => null,
                false => request.EligibilityJson,
            };
        await _db.SaveChangesAsync(ct);

        return Result.Success(ToConfigDto(config));
    }

    // ─── Internals ────────────────────────────────────────────────────────────

    private Task<MediaShareRequest?> FindAsync(
        Guid broadcasterId,
        Guid requestId,
        CancellationToken ct
    ) =>
        _db.MediaShareRequests.FirstOrDefaultAsync(
            r => r.Id == requestId && r.BroadcasterId == broadcasterId,
            ct
        );

    private async Task<int> NextQueuePositionAsync(Guid broadcasterId, CancellationToken ct)
    {
        int? max = await _db
            .MediaShareRequests.Where(r =>
                r.BroadcasterId == broadcasterId && r.Status == MediaShareStatus.Approved
            )
            .MaxAsync(r => r.QueuePosition, ct);
        return (max ?? 0) + 1;
    }

    /// <summary>
    /// Saves a removed request and pays back what the viewer's ledger entry took, together. The reference is
    /// cleared only with the refund; a failed one keeps it, so a later remove retries, and is reported to the
    /// streamer. A refund never blocks the moderation action.
    /// </summary>
    private async Task SaveAndRefundAsync(MediaShareRequest entity, CancellationToken ct)
    {
        if (entity.EntryCostLedgerEntryId is not { } costEntryId)
        {
            await _db.SaveChangesAsync(ct);
            return;
        }

        long paid = await _db
            .CurrencyLedgerEntries.AsNoTracking()
            .Where(e => e.BroadcasterId == entity.BroadcasterId && e.Id == costEntryId)
            .Select(e => -e.Amount)
            .FirstOrDefaultAsync(ct);
        if (paid > 0)
        {
            Result<MediaShareRequest> refunded = await _accounts.InOneStepAsync(
                token => RefundAndSaveAsync(entity, paid, token),
                ct
            );
            if (refunded.IsSuccess)
                return;
        }

        await SaveWholeRowAsync(entity, ct);
        await _eventBus.PublishAsync(
            new MediaRefundFailedEvent
            {
                BroadcasterId = entity.BroadcasterId,
                OccurredAt = _clock.GetUtcNow(),
                RequestId = entity.Id,
                Amount = paid,
            },
            ct
        );
    }

    private async Task<Result<MediaShareRequest>> RefundAndSaveAsync(
        MediaShareRequest entity,
        long paid,
        CancellationToken ct
    )
    {
        Result<CurrencyLedgerEntryDto> refund = await _accounts.PostLedgerEntryAsync(
            entity.BroadcasterId,
            new(
                entity.RequesterUserId,
                paid,
                nameof(CurrencyEntryType.RefundMedia),
                nameof(CurrencyLedgerSourceType.MediaShare),
                SourceId: entity.Id,
                // The ledger is unique on the event id, so two removes at once pay one refund.
                EventId: entity.Id,
                Reason: "Media share refund",
                ActorUserId: null,
                IdempotencyKey: $"media-refund:{entity.Id}"
            ),
            ct
        );
        if (refund.IsFailure)
            return Result.Failure<MediaShareRequest>(refund.ErrorMessage, refund.ErrorCode);

        entity.EntryCostLedgerEntryId = null;
        await SaveWholeRowAsync(entity, ct);
        return Result.Success(entity);
    }

    // After an undone or repeated step the context thinks the changes are saved, so every column is written.
    private async Task SaveWholeRowAsync(MediaShareRequest entity, CancellationToken ct)
    {
        _db.MediaShareRequests.Update(entity);
        await _db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Evaluates the (optional) eligibility gate. The config's REST surface sets <c>EligibilityJson</c>
    /// (the dashboard writes the subscribers-only switch); when set, <c>subOnly</c> is enforced
    /// against the viewer's community standing (the one truthfully-verifiable rule today).
    /// </summary>
    private async Task<Result> CheckEligibilityAsync(
        Guid broadcasterId,
        Guid viewerUserId,
        string? eligibilityJson,
        CancellationToken ct
    )
    {
        if (string.IsNullOrWhiteSpace(eligibilityJson))
            return Result.Success();

        bool subOnly;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(eligibilityJson);
            subOnly =
                doc.RootElement.TryGetProperty("subOnly", out JsonElement s)
                && s.ValueKind == JsonValueKind.True;
        }
        catch (JsonException)
        {
            return Result.Success(); // malformed rules never block a viewer
        }

        if (!subOnly)
            return Result.Success();

        bool isSub = await _db
            .ChannelCommunityStandings.AsNoTracking()
            .Where(s => s.BroadcasterId == broadcasterId && s.UserId == viewerUserId)
            .AnyAsync(SubscriberStanding.Rule, ct);
        return isSub switch
        {
            true => Result.Success(),
            false => Result.Failure(
                "Media submissions are subscriber-only right now.",
                "NOT_ELIGIBLE"
            ),
        };
    }

    private Task PublishPlaybackAsync(
        Guid broadcasterId,
        Guid requestId,
        string status,
        DateTime at,
        CancellationToken ct
    ) =>
        _eventBus.PublishAsync(
            new MediaSharePlaybackChangedEvent
            {
                BroadcasterId = broadcasterId,
                RequestId = requestId,
                Status = status,
                OccurredAt = at,
            },
            ct
        );

    private static string HashViewer(Guid viewerUserId) =>
        Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(viewerUserId.ToByteArray())
        )[..32];

    private async Task<MediaShareRequestDto> ToDtoAsync(MediaShareRequest r, CancellationToken ct)
    {
        User? requester = await _db.Users.FirstOrDefaultAsync(u => u.Id == r.RequesterUserId, ct);
        return ToDto(r, requester);
    }

    private static MediaShareRequestDto ToDto(MediaShareRequest r, User? requester) =>
        new(
            r.Id,
            r.RequesterUserId,
            requester?.DisplayName ?? "Unknown viewer",
            requester?.ProfileImageUrl,
            r.SourceType,
            r.SourceUrl,
            r.MediaRef,
            r.Title,
            r.DurationSeconds,
            r.ThumbnailUrl,
            r.Status,
            r.QueuePosition,
            r.RequestedAt
        );

    private static MediaShareConfigDto ToConfigDto(MediaShareConfig c) =>
        new(
            c.IsEnabled,
            c.RequireApproval,
            c.AllowTwitchClips,
            c.AllowYouTube,
            c.MaxDurationSeconds,
            c.EntryCost,
            c.MaxQueueLength,
            c.PerUserCooldownSeconds,
            c.EligibilityJson,
            c.ConfigSchemaVersion
        );

    private static bool IsValidJson(string json)
    {
        try
        {
            using JsonDocument _ = JsonDocument.Parse(json);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
