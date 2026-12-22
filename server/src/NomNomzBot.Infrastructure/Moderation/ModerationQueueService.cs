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
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Enums;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// The unified moderation review queue (moderation.md J.1) — the AutoMod held-message path. Backed by
/// <see cref="ModerationQueueItem"/>: <see cref="EnqueueHeldMessageAsync"/> is called by the AutoMod event
/// handler on <c>automod.message.hold</c>; a moderator lists the pending queue and resolves each via
/// <see cref="ResolveAsync"/>, which relays through <see cref="ITwitchModerationApi.ManageHeldAutoModMessageAsync"/>
/// before recording the local resolution. <see cref="ApplyExternalResolutionAsync"/> closes a row when Twitch
/// reports the message was resolved outside this dashboard (another moderator, or Twitch auto-expiry).
/// </summary>
public sealed class ModerationQueueService : IModerationQueueService
{
    private static readonly HashSet<string> QueueStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "pending",
        "approved",
        "denied",
        "actioned",
        "expired",
    };

    private readonly IApplicationDbContext _db;
    private readonly IUserService _users;
    private readonly ITwitchModerationApi _moderation;
    private readonly IModerationService _actions;
    private readonly IEventBus _events;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ModerationQueueService> _logger;

    public ModerationQueueService(
        IApplicationDbContext db,
        IUserService users,
        ITwitchModerationApi moderation,
        IModerationService actions,
        IEventBus events,
        TimeProvider timeProvider,
        ILogger<ModerationQueueService> logger
    )
    {
        _db = db;
        _users = users;
        _moderation = moderation;
        _actions = actions;
        _events = events;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<Result<Guid>> EnqueueHeldMessageAsync(
        Guid broadcasterId,
        string autoModMessageId,
        string twitchUserId,
        string username,
        string messageContent,
        string category,
        CancellationToken cancellationToken = default,
        ModerationQueueSource source = ModerationQueueSource.AutoMod,
        string provider = AuthEnums.Platform.Twitch
    )
    {
        // One held message is one row per channel, whichever source reports it (a chat message can trip an
        // AutoMod hold and a chat filter at once). A repeat returns the row that already exists. Only an
        // AutoMod row relays its verdict to Twitch, so a late AutoMod hold takes over a pending filter row.
        ModerationQueueItem? existing = await FindHeldRowAsync(
            broadcasterId,
            autoModMessageId,
            cancellationToken
        );
        if (existing is not null)
        {
            await UpgradeToAutoModAsync(existing, source, category, cancellationToken);
            return Result.Success(existing.Id);
        }

        Guid? targetUserId = null;
        Result<UserDto> user = await _users.GetOrCreateAsync(
            twitchUserId,
            username,
            username,
            provider,
            cancellationToken
        );
        if (user.IsSuccess && Guid.TryParse(user.Value.Id, out Guid resolved))
            targetUserId = resolved;

        ModerationQueueItem item = new()
        {
            BroadcasterId = broadcasterId,
            Source = source,
            Status = ModerationQueueStatus.Pending,
            TargetUserId = targetUserId,
            TargetTwitchUserId = twitchUserId,
            TargetUsernameSnapshot = username,
            AutoModMessageId = autoModMessageId,
            MessageContentSnapshot = Truncate(messageContent, 500),
            AutoModCategory = category,
        };
        _db.ModerationQueueItems.Add(item);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Lost a race to the unique (channel, message id) index: the other writer's row is the one.
            _db.Entry(item).State = EntityState.Detached;
            ModerationQueueItem? winner = await FindHeldRowAsync(
                broadcasterId,
                autoModMessageId,
                cancellationToken
            );
            if (winner is null)
                throw;
            await UpgradeToAutoModAsync(winner, source, category, cancellationToken);
            return Result.Success(winner.Id);
        }
        await PublishChangedAsync(item, resolvedByName: null, cancellationToken);
        return Result.Success(item.Id);
    }

    /// <summary>
    /// The row keeps the sender's raw platform id. When the resolved person does not hold it as their Twitch id,
    /// a Twitch ban or timeout would hit a stranger with the same number.
    /// </summary>
    private Task<bool> IsSenderFromAnotherPlatformAsync(
        ModerationQueueItem item,
        CancellationToken cancellationToken
    ) =>
        _db.Users.AnyAsync(
            user =>
                user.Id == item.TargetUserId
                && (user.TwitchUserId == null || user.TwitchUserId != item.TargetTwitchUserId),
            cancellationToken
        );

    public async Task<Result<Guid>> EnqueueFlagAsync(
        Guid broadcasterId,
        ModerationQueueSource source,
        Guid targetUserId,
        string twitchUserId,
        string? username,
        string reason,
        CancellationToken cancellationToken = default
    )
    {
        Guid existing = await _db
            .ModerationQueueItems.Where(i =>
                i.BroadcasterId == broadcasterId
                && i.Source == source
                && i.TargetUserId == targetUserId
                && i.Status == ModerationQueueStatus.Pending
            )
            .Select(i => i.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (existing != Guid.Empty)
            return Result.Success(existing);

        ModerationQueueItem item = new()
        {
            BroadcasterId = broadcasterId,
            Source = source,
            Status = ModerationQueueStatus.Pending,
            TargetUserId = targetUserId,
            TargetTwitchUserId = twitchUserId,
            TargetUsernameSnapshot = username,
            MessageContentSnapshot = Truncate(reason, 500),
        };
        _db.ModerationQueueItems.Add(item);
        await _db.SaveChangesAsync(cancellationToken);
        await PublishChangedAsync(item, resolvedByName: null, cancellationToken);
        return Result.Success(item.Id);
    }

    public async Task ApplyExternalResolutionAsync(
        Guid broadcasterId,
        string autoModMessageId,
        string twitchStatus,
        CancellationToken cancellationToken = default,
        string? resolvedByName = null
    )
    {
        ModerationQueueItem? item = await _db.ModerationQueueItems.FirstOrDefaultAsync(
            i =>
                i.BroadcasterId == broadcasterId
                && i.AutoModMessageId == autoModMessageId
                && i.Status == ModerationQueueStatus.Pending,
            cancellationToken
        );
        if (item is null)
            return;

        item.Status = twitchStatus.Trim().ToLowerInvariant() switch
        {
            "approved" => ModerationQueueStatus.Approved,
            "denied" => ModerationQueueStatus.Denied,
            _ => ModerationQueueStatus.Expired,
        };
        item.ResolutionAction = twitchStatus;
        item.ResolvedAt = _timeProvider.GetUtcNow().UtcDateTime;
        // ResolvedByUserId stays null — this resolution happened outside the dashboard.
        await _db.SaveChangesAsync(cancellationToken);
        await PublishChangedAsync(item, resolvedByName, cancellationToken);
        if (item.Status == ModerationQueueStatus.Approved)
            await PublishApprovedLineAsync(item, cancellationToken);
    }

    // Tells the moderators' chat feed the item opened or changed, so its line appears or updates in place.
    private Task PublishChangedAsync(
        ModerationQueueItem item,
        string? resolvedByName,
        CancellationToken cancellationToken
    ) =>
        _events.PublishAsync(
            new ModerationQueueItemChangedEvent
            {
                BroadcasterId = item.BroadcasterId,
                OccurredAt = _timeProvider.GetUtcNow(),
                ItemId = item.Id,
                Source = item.Source.ToString().ToLowerInvariant(),
                Status = item.Status.ToString().ToLowerInvariant(),
                TargetTwitchUserId = item.TargetTwitchUserId,
                TargetUsername = item.TargetUsernameSnapshot,
                Message = item.MessageContentSnapshot,
                Category = item.AutoModCategory,
                HeldAt = item.CreatedAt,
                ResolvedAt = item.ResolvedAt,
                ResolvedByName = resolvedByName,
                ResolutionAction = item.ResolutionAction,
            },
            cancellationToken
        );

    // The bot dropped this line while it was held; the approval lets it handle the line once.
    private async Task PublishApprovedLineAsync(
        ModerationQueueItem item,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrEmpty(item.AutoModMessageId))
            return;

        await _events.PublishAsync(
            new HeldChatLineApprovedEvent
            {
                BroadcasterId = item.BroadcasterId,
                MessageId = item.AutoModMessageId,
            },
            cancellationToken
        );
    }

    public async Task<Result<List<ModerationQueueItemDto>>> ListAsync(
        string broadcasterId,
        string status,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<List<ModerationQueueItemDto>>(broadcasterId);
        if (!QueueStatuses.Contains(status))
            return Result.Failure<List<ModerationQueueItemDto>>(
                $"Unknown queue status '{status}'. Valid: {string.Join(", ", QueueStatuses)}.",
                "VALIDATION_FAILED"
            );

        ModerationQueueStatus parsedStatus = Enum.Parse<ModerationQueueStatus>(
            status,
            ignoreCase: true
        );
        List<ModerationQueueItem> items = await _db
            .ModerationQueueItems.Where(i =>
                i.BroadcasterId == tenantId && i.Status == parsedStatus
            )
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync(cancellationToken);

        Dictionary<Guid, string> names = await ResolveNamesAsync(
            items.Select(i => i.ResolvedByUserId),
            cancellationToken
        );
        return Result.Success(items.Select(i => ToDto(i, names)).ToList());
    }

    public async Task<Result<ResolveModerationQueueItemResultDto>> ResolveAsync(
        string broadcasterId,
        Guid queueItemId,
        ResolveModerationQueueItemRequest request,
        string? resolverUserId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.NotFound<ResolveModerationQueueItemResultDto>(
                "Moderation queue item",
                queueItemId.ToString()
            );

        bool? approveParsed = request.Action.Trim().ToLowerInvariant() switch
        {
            "approve" => true,
            "deny" => false,
            _ => null,
        };
        if (approveParsed is not bool approve)
            return Result.Failure<ResolveModerationQueueItemResultDto>(
                "Unknown action. Supported: approve, deny.",
                "VALIDATION_FAILED"
            );

        string followUp = request.FollowUp?.Trim().ToLowerInvariant() ?? "none";
        if (followUp is not ("none" or "timeout" or "ban"))
            return Result.Failure<ResolveModerationQueueItemResultDto>(
                "Unknown follow-up. Supported: none, timeout, ban.",
                "VALIDATION_FAILED"
            );
        if (followUp != "none" && approve)
            return Result.Failure<ResolveModerationQueueItemResultDto>(
                "A follow-up action is only valid with a deny.",
                "VALIDATION_FAILED"
            );
        if (followUp == "timeout")
        {
            int? seconds = request.TimeoutSeconds;
            if (seconds is null || seconds < 1 || seconds > 1209600)
                return Result.Failure<ResolveModerationQueueItemResultDto>(
                    "Timeout length must be between 1 second and 14 days (1209600 seconds).",
                    "VALIDATION_FAILED"
                );
        }
        Guid operatorGuid = Guid.Empty;
        if (followUp != "none" && !Guid.TryParse(resolverUserId, out operatorGuid))
            return Result.Failure<ResolveModerationQueueItemResultDto>(
                "A timeout or ban follow-up requires a signed-in operator.",
                "VALIDATION_FAILED"
            );

        ModerationQueueItem? item = await _db.ModerationQueueItems.FirstOrDefaultAsync(
            i => i.Id == queueItemId && i.BroadcasterId == tenantId,
            cancellationToken
        );
        if (item is null)
            return Errors.NotFound<ResolveModerationQueueItemResultDto>(
                "Moderation queue item",
                queueItemId.ToString()
            );
        if (item.Status != ModerationQueueStatus.Pending)
            return Result.Failure<ResolveModerationQueueItemResultDto>(
                "This item has already been resolved.",
                "VALIDATION_FAILED"
            );
        // Only AutoMod holds live on Twitch's side; a chat-filter item was already deleted (or only flagged),
        // and a flag (heat crossing, report) has no held message, so their verdict is recorded locally.
        bool relaysToAutoMod = item.Source == ModerationQueueSource.AutoMod;
        if (relaysToAutoMod && string.IsNullOrEmpty(item.AutoModMessageId))
            return Result.Failure<ResolveModerationQueueItemResultDto>(
                "This queue item has no held message to resolve.",
                "VALIDATION_FAILED"
            );
        if (followUp != "none" && string.IsNullOrEmpty(item.TargetTwitchUserId))
            return Result.Failure<ResolveModerationQueueItemResultDto>(
                "This held message has no sender to act on.",
                "VALIDATION_FAILED"
            );
        if (followUp != "none" && await IsSenderFromAnotherPlatformAsync(item, cancellationToken))
            return Result.Failure<ResolveModerationQueueItemResultDto>(
                "This sender is not on Twitch, so a timeout or ban from the queue cannot reach them.",
                "VALIDATION_FAILED"
            );

        if (relaysToAutoMod)
        {
            Result relay = await _moderation.ManageHeldAutoModMessageAsync(
                tenantId,
                item.AutoModMessageId!,
                approve,
                cancellationToken
            );
            if (relay is { IsFailure: true, ErrorCode: TwitchErrorCodes.NotFound })
            {
                // Twitch no longer holds the message (it expired, or another moderator handled it unseen):
                // nothing can be resolved, so close the row instead of leaving it stuck in the queue.
                await CloseAsExpiredAsync(item, cancellationToken);
                return Result.Failure<ResolveModerationQueueItemResultDto>(
                    "Twitch no longer holds this message, so it was closed.",
                    "AUTOMOD_MESSAGE_GONE"
                );
            }
            if (relay.IsFailure)
            {
                _logger.LogWarning(
                    "AutoMod queue resolve failed for item {ItemId}: {Error}",
                    item.Id,
                    relay.ErrorMessage
                );
                return Result.Failure<ResolveModerationQueueItemResultDto>(
                    relay.ErrorMessage!,
                    relay.ErrorCode!
                );
            }
        }

        item.Status = approve ? ModerationQueueStatus.Approved : ModerationQueueStatus.Denied;
        item.ResolutionAction = approve ? "approved" : "denied";
        item.ResolvedByUserId = Guid.TryParse(resolverUserId, out Guid resolverGuid) switch
        {
            true => resolverGuid,
            false => null,
        };
        item.ResolvedAt = _timeProvider.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(cancellationToken);
        if (approve)
            await PublishApprovedLineAsync(item, cancellationToken);

        // The deny is now a fact on Twitch and locally. A follow-up failure from here on must never undo
        // it — the moderator gets the item back as denied plus the follow-up error, and acts again by hand.
        string? followUpError = null;
        if (followUp != "none")
        {
            Result<ModerationActionResult> followUpResult = (followUp == "ban") switch
            {
                true => await _actions.BanAsync(
                    broadcasterId,
                    operatorGuid,
                    item.TargetTwitchUserId!,
                    request.Reason,
                    null,
                    cancellationToken
                ),
                false => await _actions.TimeoutAsync(
                    broadcasterId,
                    operatorGuid,
                    item.TargetTwitchUserId!,
                    request.TimeoutSeconds!.Value,
                    request.Reason,
                    null,
                    cancellationToken
                ),
            };
            if (followUpResult.IsSuccess)
            {
                item.ResolutionAction = followUp == "ban" ? "denied_banned" : "denied_timeout";
                await _db.SaveChangesAsync(cancellationToken);
            }
            else
            {
                followUpError = followUpResult.ErrorMessage ?? "The follow-up action failed.";
                _logger.LogWarning(
                    "AutoMod queue follow-up {FollowUp} failed for item {ItemId}: {Error}",
                    followUp,
                    item.Id,
                    followUpError
                );
            }
        }

        Dictionary<Guid, string> names = await ResolveNamesAsync(
            [item.ResolvedByUserId],
            cancellationToken
        );
        await PublishChangedAsync(
            item,
            item.ResolvedByUserId is { } resolver ? names.GetValueOrDefault(resolver) : null,
            cancellationToken
        );
        return Result.Success(
            new ResolveModerationQueueItemResultDto(ToDto(item, names), followUpError)
        );
    }

    public async Task<int> ExpireStaleAutoModAsync(
        TimeSpan olderThan,
        CancellationToken cancellationToken = default
    )
    {
        DateTime cutoff = _timeProvider.GetUtcNow().UtcDateTime - olderThan;
        List<ModerationQueueItem> stale = await _db
            .ModerationQueueItems.Where(i =>
                i.Source == ModerationQueueSource.AutoMod
                && i.Status == ModerationQueueStatus.Pending
                && i.CreatedAt < cutoff
            )
            .ToListAsync(cancellationToken);

        foreach (ModerationQueueItem item in stale)
            await CloseAsExpiredAsync(item, cancellationToken);
        return stale.Count;
    }

    private Task<ModerationQueueItem?> FindHeldRowAsync(
        Guid broadcasterId,
        string autoModMessageId,
        CancellationToken cancellationToken
    ) =>
        _db
            .ModerationQueueItems.Where(i =>
                i.BroadcasterId == broadcasterId && i.AutoModMessageId == autoModMessageId
            )
            .OrderBy(i => i.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    // A pending row another source opened becomes the AutoMod row once Twitch reports the hold, so the
    // moderator's verdict on it reaches Twitch. A resolved row stays as it was.
    private async Task UpgradeToAutoModAsync(
        ModerationQueueItem existing,
        ModerationQueueSource source,
        string category,
        CancellationToken cancellationToken
    )
    {
        if (
            source != ModerationQueueSource.AutoMod
            || existing.Source == ModerationQueueSource.AutoMod
            || existing.Status != ModerationQueueStatus.Pending
        )
            return;
        existing.Source = ModerationQueueSource.AutoMod;
        existing.AutoModCategory = category;
        await _db.SaveChangesAsync(cancellationToken);
        await PublishChangedAsync(existing, resolvedByName: null, cancellationToken);
    }

    // Closes a row Twitch no longer holds and tells the dashboard (the same event a Twitch-reported expiry
    // raises, so the queue panel and the attention inbox refresh).
    private async Task CloseAsExpiredAsync(
        ModerationQueueItem item,
        CancellationToken cancellationToken
    )
    {
        item.Status = ModerationQueueStatus.Expired;
        item.ResolutionAction = "expired";
        item.ResolvedAt = _timeProvider.GetUtcNow().UtcDateTime;
        item.ResolvedByUserId = null;
        await _db.SaveChangesAsync(cancellationToken);
        await PublishChangedAsync(item, resolvedByName: null, cancellationToken);

        await _events.PublishAsync(
            new AutoModMessageUpdatedEvent
            {
                BroadcasterId = item.BroadcasterId,
                MessageId = item.AutoModMessageId ?? string.Empty,
                UserId = item.TargetTwitchUserId ?? string.Empty,
                UserDisplayName = item.TargetUsernameSnapshot ?? string.Empty,
                UserLogin = item.TargetUsernameSnapshot ?? string.Empty,
                ModeratorId = string.Empty,
                ModeratorDisplayName = string.Empty,
                Status = "expired",
            },
            cancellationToken
        );
    }

    private async Task<Dictionary<Guid, string>> ResolveNamesAsync(
        IEnumerable<Guid?> ids,
        CancellationToken cancellationToken
    )
    {
        List<Guid> distinct = [.. ids.Where(id => id.HasValue).Select(id => id!.Value).Distinct()];
        if (distinct.Count == 0)
            return new();

        return await _db
            .Users.Where(u => distinct.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);
    }

    private static string? Truncate(string? value, int maxLength) =>
        value is null || value.Length <= maxLength ? value : value[..maxLength];

    private static ModerationQueueItemDto ToDto(
        ModerationQueueItem item,
        Dictionary<Guid, string> names
    ) =>
        new(
            item.Id,
            item.Source.ToString().ToLowerInvariant(),
            item.Status.ToString().ToLowerInvariant(),
            item.TargetTwitchUserId,
            item.TargetUsernameSnapshot,
            item.MessageContentSnapshot,
            item.AutoModCategory,
            item.CreatedAt,
            item.ResolvedAt,
            item.ResolvedByUserId is { } resolver ? names.GetValueOrDefault(resolver) : null,
            item.ResolutionAction
        );
}
