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

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.ChatFilters;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Moderation;

public class ModerationService : IModerationService
{
    private const string RuleRecordType = StaffRecordTypes.Rule;
    private const string ActionRecordType = ModerationActionRecord.RecordType;
    private const string RuleAuditRecordType = StaffRecordTypes.RuleAction;
    private const string NoteRecordType = StaffRecordTypes.Note;
    private const int NoteMaxLength = 2000;

    private readonly IApplicationDbContext _db;
    private readonly ITwitchModerationApi _moderation;
    private readonly ITwitchModeratorsApi _moderators;
    private readonly IChannelRegistry _registry;
    private readonly TimeProvider _clock;
    private readonly ILogger<ModerationService> _logger;
    private readonly IEventBus _eventBus;

    // Every non-Twitch channel (YouTube, Kick) moderates through its own platform; Twitch stays on Helix below.
    private readonly IChannelPlatformModerator _platformModerator;

    // Twitch has no read for one person's suspicious-user flag, so the bot keeps what Twitch last said.
    private readonly ILowTrustStatusService _suspiciousFlags;

    public ModerationService(
        IApplicationDbContext db,
        ITwitchModerationApi moderation,
        ITwitchModeratorsApi moderators,
        IChannelRegistry registry,
        TimeProvider clock,
        ILogger<ModerationService> logger,
        IEventBus eventBus,
        IChannelPlatformModerator platformModerator,
        ILowTrustStatusService suspiciousFlags
    )
    {
        _db = db;
        _moderation = moderation;
        _moderators = moderators;
        _registry = registry;
        _clock = clock;
        _logger = logger;
        _eventBus = eventBus;
        _platformModerator = platformModerator;
        _suspiciousFlags = suspiciousFlags;
    }

    public async Task<Result<ModerationActionResult>> TimeoutAsync(
        string broadcasterId,
        Guid operatorUserId,
        string targetUserId,
        int durationSeconds,
        string? reason = null,
        string? moderatorId = null,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<ModerationActionResult>(broadcasterId);

        // A timeout duration is a dangerous input: silently treating a missing/zero/negative value as
        // "forever" is exactly the fallback this guard rules out. A timeout ALWAYS needs a positive duration —
        // no Twitch call is issued, and nothing is recorded, until the caller supplies one.
        if (durationSeconds <= 0)
            return Result.Failure<ModerationActionResult>(
                "A timeout needs a positive duration in seconds.",
                "VALIDATION_FAILED"
            );

        Result guard = await EnsureTargetIsModeratableAsync(
            tenantId,
            targetUserId,
            "timeout",
            cancellationToken
        );
        if (guard.IsFailure)
            return Result.Failure<ModerationActionResult>(guard.ErrorMessage!, guard.ErrorCode!);

        string provider = await ResolveProviderAsync(tenantId, cancellationToken);
        if (provider != AuthEnums.Platform.Twitch)
            return await RecordWhenAppliedAsync(
                await _platformModerator.TimeoutAsync(
                    tenantId,
                    provider,
                    targetUserId,
                    durationSeconds,
                    reason,
                    cancellationToken
                ),
                provider,
                tenantId,
                "timeout",
                targetUserId,
                reason,
                durationSeconds,
                moderatorId,
                cancellationToken
            );

        Result<string> broadcaster = await ResolveBroadcasterTwitchIdAsync(
            tenantId,
            cancellationToken
        );
        if (broadcaster.IsFailure)
            return broadcaster.WithValue<ModerationActionResult>(default!);

        // Enforce on Twitch FIRST, and only record the action once Twitch actually applied it. The dashboard's
        // action log and banned-viewers list are built from these local records, so recording before (or
        // regardless of) the Helix call is what let a timeout Twitch rejected show up as if it had happened. The
        // call is signed with the OPERATOR's own token (moderator_id = operator), so Twitch attributes the timeout
        // to them and it works on any channel they moderate.
        Result<TwitchBanResult> twitchResult = await _moderation.TimeoutAsOperatorAsync(
            operatorUserId,
            broadcaster.Value,
            targetUserId,
            durationSeconds,
            reason,
            cancellationToken
        );
        if (twitchResult.IsFailure)
            return Result.Failure<ModerationActionResult>(
                twitchResult.ErrorMessage ?? "Twitch rejected the timeout.",
                twitchResult.ErrorCode ?? "TWITCH_ERROR",
                errorData: twitchResult.ErrorData
            );

        return await RecordActionAsync(
            tenantId,
            "timeout",
            targetUserId,
            reason,
            durationSeconds,
            moderatorId,
            cancellationToken
        );
    }

    public async Task<Result<ModerationActionResult>> BanAsync(
        string broadcasterId,
        Guid operatorUserId,
        string targetUserId,
        string? reason = null,
        string? moderatorId = null,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<ModerationActionResult>(broadcasterId);

        Result guard = await EnsureTargetIsModeratableAsync(
            tenantId,
            targetUserId,
            "ban",
            cancellationToken
        );
        if (guard.IsFailure)
            return Result.Failure<ModerationActionResult>(guard.ErrorMessage!, guard.ErrorCode!);

        string provider = await ResolveProviderAsync(tenantId, cancellationToken);
        if (provider != AuthEnums.Platform.Twitch)
            return await RecordWhenAppliedAsync(
                await _platformModerator.BanAsync(
                    tenantId,
                    provider,
                    targetUserId,
                    reason,
                    cancellationToken
                ),
                provider,
                tenantId,
                "ban",
                targetUserId,
                reason,
                null,
                moderatorId,
                cancellationToken
            );

        Result<string> broadcaster = await ResolveBroadcasterTwitchIdAsync(
            tenantId,
            cancellationToken
        );
        if (broadcaster.IsFailure)
            return broadcaster.WithValue<ModerationActionResult>(default!);

        // Enforce on Twitch FIRST, and only record the ban once Twitch actually applied it. The dashboard's
        // banned-viewers list is built from these local records, so recording before (or regardless of) the
        // Helix result is exactly what let a ban Twitch rejected — e.g. banning the broadcaster — show as real. The
        // call is signed with the OPERATOR's own token (moderator_id = operator), so Twitch attributes the ban to
        // them and it works on any channel they moderate.
        Result<TwitchBanResult> twitchResult = await _moderation.BanAsOperatorAsync(
            operatorUserId,
            broadcaster.Value,
            targetUserId,
            reason,
            cancellationToken
        );
        if (twitchResult.IsFailure)
            return Result.Failure<ModerationActionResult>(
                twitchResult.ErrorMessage ?? "Twitch rejected the ban.",
                twitchResult.ErrorCode ?? "TWITCH_ERROR",
                errorData: twitchResult.ErrorData
            );

        return await RecordActionAsync(
            tenantId,
            "ban",
            targetUserId,
            reason,
            null,
            moderatorId,
            cancellationToken
        );
    }

    public async Task<Result<ModerationActionResult>> UnbanAsync(
        string broadcasterId,
        Guid operatorUserId,
        string targetUserId,
        string? moderatorId = null,
        CancellationToken cancellationToken = default,
        string? platform = null
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<ModerationActionResult>(broadcasterId);

        // A row the bot banned on YouTube is lifted on YouTube, also when it shows on the Twitch channel.
        Guid? youTubeTenant = platform switch
        {
            null or AuthEnums.Platform.YouTube => await FindYouTubeBanTenantAsync(
                tenantId,
                targetUserId,
                cancellationToken
            ),
            _ => null,
        };
        string provider = youTubeTenant switch
        {
            null => await ResolveProviderAsync(tenantId, cancellationToken),
            _ => AuthEnums.Platform.YouTube,
        };
        // The same number can be somebody else here, so a ban from another platform is never lifted by number.
        if (platform is not null && platform != provider)
            return Result.Failure<ModerationActionResult>(
                $"The bot found no ban for this viewer on {ChannelPlatformModerator.DisplayName(platform)} in this channel.",
                "NOT_FOUND"
            );

        if (provider != AuthEnums.Platform.Twitch)
        {
            Result lifted = await _platformModerator.UnbanAsync(
                youTubeTenant ?? tenantId,
                provider,
                targetUserId,
                cancellationToken
            );
            // The ban belongs to the YouTube channel, so the unban is written there too.
            if (youTubeTenant is { } bannedIn && bannedIn != tenantId)
                await RecordWhenAppliedAsync(
                    lifted,
                    provider,
                    bannedIn,
                    "unban",
                    targetUserId,
                    null,
                    null,
                    moderatorId,
                    cancellationToken
                );

            return await RecordWhenAppliedAsync(
                lifted,
                provider,
                tenantId,
                "unban",
                targetUserId,
                null,
                null,
                moderatorId,
                cancellationToken
            );
        }

        Result<string> broadcaster = await ResolveBroadcasterTwitchIdAsync(
            tenantId,
            cancellationToken
        );
        if (broadcaster.IsFailure)
            return broadcaster.WithValue<ModerationActionResult>(default!);

        // Lift on Twitch FIRST, and only record the unban once Twitch actually cleared it — the same law as
        // the ban. Recording first and treating the Helix call as best effort let a refused unban read as
        // done: the mod log said "unbanned" and the trust-and-safety desk reported an automatic action as
        // reversed while the viewer stayed banned. Signed with the OPERATOR's own token (moderator_id =
        // operator); an unban of a user who is not banned counts as cleared.
        Result twitchResult = await _moderation.UnbanAsOperatorAsync(
            operatorUserId,
            broadcaster.Value,
            targetUserId,
            cancellationToken
        );
        if (twitchResult.IsFailure)
            return Result.Failure<ModerationActionResult>(
                twitchResult.ErrorMessage ?? "Twitch rejected the unban.",
                twitchResult.ErrorCode ?? "TWITCH_ERROR",
                errorData: twitchResult.ErrorData
            );

        return await RecordActionAsync(
            tenantId,
            "unban",
            targetUserId,
            null,
            null,
            moderatorId,
            cancellationToken
        );
    }

    public async Task<Result<ModerationRuleDetail>> CreateRuleAsync(
        string broadcasterId,
        CreateModerationRuleRequest request,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<ModerationRuleDetail>(broadcasterId);

        bool channelExists = await _db.Channels.AnyAsync(c => c.Id == tenantId, cancellationToken);
        if (!channelExists)
            return Errors.ChannelNotFound<ModerationRuleDetail>(broadcasterId);

        Result actionGuard = ValidateRuleAction(request.Action, request.DurationSeconds);
        if (actionGuard.IsFailure)
            return Result.Failure<ModerationRuleDetail>(
                actionGuard.ErrorMessage!,
                actionGuard.ErrorCode!
            );

        ModerationRuleData ruleData = new()
        {
            Name = request.Name,
            Type = request.Type,
            Action = request.Action,
            DurationSeconds = request.DurationSeconds,
            Reason = request.Reason,
            Settings = request.Settings ?? new Dictionary<string, object?>(),
            ExemptRoles = request.ExemptRoles ?? [],
            IsEnabled = true,
        };

        Record record = new()
        {
            BroadcasterId = tenantId,
            RecordType = RuleRecordType,
            Data = JsonSerializer.Serialize(ruleData),
            UserId = broadcasterId, // system record — use broadcaster as owner
        };

        _db.Records.Add(record);
        await _db.SaveChangesAsync(cancellationToken);
        await PublishConfigChangedAsync(tenantId, record.Id, "created", cancellationToken);

        return Result.Success(
            new ModerationRuleDetail(
                record.Id,
                ruleData.Name,
                ruleData.Type,
                ruleData.IsEnabled,
                ruleData.Action,
                ruleData.DurationSeconds,
                ruleData.Reason,
                ruleData.Settings,
                ruleData.ExemptRoles,
                record.CreatedAt,
                record.UpdatedAt
            )
        );
    }

    public async Task<Result> DeleteRuleAsync(
        string broadcasterId,
        int ruleId,
        string? actorId = null,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Result.Failure($"Moderation rule '{ruleId}' was not found.", "NOT_FOUND");

        Record? record = await _db.Records.FirstOrDefaultAsync(
            r => r.Id == ruleId && r.BroadcasterId == tenantId && r.RecordType == RuleRecordType,
            cancellationToken
        );

        if (record is null)
            return Result.Failure($"Moderation rule '{ruleId}' was not found.", "NOT_FOUND");

        ModerationRuleData? ruleData = TryDeserializeRule(record, tenantId);

        // Record the deletion to the channel's audit trail BEFORE the row is removed — mirrors
        // CommandService.DeleteAsync (S013): a destructive, no-undo action with nothing else naming who did it
        // once the Record row is gone. Kept as its own record type so this rule-authoring event is never mixed
        // with ActionRecordType's Twitch-target (viewer ban/timeout) assumptions.
        _db.Records.Add(
            new()
            {
                BroadcasterId = tenantId,
                RecordType = RuleAuditRecordType,
                Data = JsonSerializer.Serialize(
                    new RuleAuditActionData { Action = "rule_deleted", Subject = ruleData?.Name }
                ),
                UserId = actorId ?? tenantId.ToString(),
            }
        );

        _db.Records.Remove(record);
        await _db.SaveChangesAsync(cancellationToken);
        await PublishConfigChangedAsync(tenantId, record.Id, "deleted", cancellationToken);

        return Result.Success();
    }

    public async Task<Result<ModerationRuleDetail>> UpdateRuleAsync(
        string broadcasterId,
        int ruleId,
        UpdateModerationRuleRequest request,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.NotFound<ModerationRuleDetail>("Moderation rule", ruleId.ToString());

        Record? record = await _db.Records.FirstOrDefaultAsync(
            r => r.Id == ruleId && r.BroadcasterId == tenantId && r.RecordType == RuleRecordType,
            cancellationToken
        );

        if (record is null)
            return Errors.NotFound<ModerationRuleDetail>("Moderation rule", ruleId.ToString());

        ModerationRuleData ruleData =
            JsonSerializer.Deserialize<ModerationRuleData>(record.Data) ?? new ModerationRuleData();

        if (request.Name is not null)
            ruleData.Name = request.Name;
        if (request.Action is not null)
            ruleData.Action = request.Action;
        if (request.DurationSeconds.HasValue)
            ruleData.DurationSeconds = request.DurationSeconds.Value;
        if (request.Reason is not null)
            ruleData.Reason = request.Reason;
        if (request.Settings is not null)
            ruleData.Settings = request.Settings;
        if (request.ExemptRoles is not null)
            ruleData.ExemptRoles = request.ExemptRoles;
        if (request.IsEnabled.HasValue)
            ruleData.IsEnabled = request.IsEnabled.Value;

        // Validate the MERGED state — a request that only touches DurationSeconds must still be checked against
        // whatever Action the rule already carries (and vice versa), so a two-step edit (set Action=timeout, then
        // later add a duration) can never leave the rule armed with a timeout action and no positive duration.
        Result actionGuard = ValidateRuleAction(ruleData.Action, ruleData.DurationSeconds);
        if (actionGuard.IsFailure)
            return Result.Failure<ModerationRuleDetail>(
                actionGuard.ErrorMessage!,
                actionGuard.ErrorCode!
            );

        record.Data = JsonSerializer.Serialize(ruleData);
        // UpdatedAt stamped by AuditableEntityInterceptor on save.

        await _db.SaveChangesAsync(cancellationToken);
        await PublishConfigChangedAsync(tenantId, record.Id, "updated", cancellationToken);

        return Result.Success(
            new ModerationRuleDetail(
                record.Id,
                ruleData.Name,
                ruleData.Type,
                ruleData.IsEnabled,
                ruleData.Action,
                ruleData.DurationSeconds,
                ruleData.Reason,
                ruleData.Settings,
                ruleData.ExemptRoles,
                record.CreatedAt,
                record.UpdatedAt
            )
        );
    }

    private static readonly HashSet<string> ValidRuleActions = new(StringComparer.OrdinalIgnoreCase)
    {
        "timeout",
        "ban",
        "delete",
    };

    /// <summary>
    /// The single gate every write to a moderation rule's Action/DurationSeconds pair passes through — used by
    /// both <see cref="CreateRuleAsync"/> and <see cref="UpdateRuleAsync"/> (the latter on the MERGED state, so a
    /// partial edit can't leave an invalid combination behind). An unrecognized action is rejected outright — the
    /// enforcement switch (<c>AutoModerationHandler.ApplyActionAsync</c>) only knows timeout/ban/delete, so
    /// anything else would silently no-op when the rule actually fires. A "timeout" action MUST carry a positive
    /// duration: null, zero, or negative all fail here rather than reaching the enforcement path, where a missing
    /// duration would default to a fallback timeout — never a ban — but a zero/negative value would be forwarded
    /// to Twitch as-is.
    /// </summary>
    private static Result ValidateRuleAction(string action, int? durationSeconds)
    {
        if (!ValidRuleActions.Contains(action))
            return Result.Failure(
                $"Unknown moderation rule action '{action}'. Supported: timeout, ban, delete.",
                "VALIDATION_FAILED"
            );

        if (
            string.Equals(action, "timeout", StringComparison.OrdinalIgnoreCase)
            && durationSeconds is not > 0
        )
            return Result.Failure(
                "A timeout rule needs a positive DurationSeconds — it is never inferred from an empty value.",
                "VALIDATION_FAILED"
            );

        return Result.Success();
    }

    public async Task<Result<PagedList<ModerationRuleListItem>>> ListRulesAsync(
        string broadcasterId,
        PaginationParams pagination,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<PagedList<ModerationRuleListItem>>(broadcasterId);

        IQueryable<Record> query = _db.Records.Where(r =>
            r.BroadcasterId == tenantId && r.RecordType == RuleRecordType
        );

        int total = await query.CountAsync(cancellationToken);

        List<Record> records = await query
            .OrderByDescending(r => r.CreatedAt)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(cancellationToken);

        List<ModerationRuleListItem> items =
        [
            .. records.Select(r =>
            {
                ModerationRuleData data =
                    JsonSerializer.Deserialize<ModerationRuleData>(r.Data)
                    ?? new ModerationRuleData();
                return new ModerationRuleListItem(
                    r.Id,
                    data.Name,
                    data.Type,
                    data.IsEnabled,
                    data.Action,
                    data.DurationSeconds,
                    r.CreatedAt
                );
            }),
        ];

        return Result.Success(
            new PagedList<ModerationRuleListItem>(
                items,
                pagination.Page,
                pagination.PageSize,
                total
            )
        );
    }

    public async Task<Result<PagedList<ModerationActionLog>>> GetActionsAsync(
        string broadcasterId,
        PaginationParams pagination,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<PagedList<ModerationActionLog>>(broadcasterId);

        IQueryable<Record> query = _db.Records.Where(r =>
            r.BroadcasterId == tenantId && r.RecordType == ActionRecordType
        );

        int total = await query.CountAsync(cancellationToken);

        List<Record> records = await query
            .OrderByDescending(r => r.CreatedAt)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(cancellationToken);

        // Record.UserId is either a Twitch user id or a broadcaster UUID — ResolveUsernamesAsync handles both.
        Dictionary<string, string> usernamesByTwitchId = await ResolveUsernamesAsync(
            records.Select(r => r.UserId),
            cancellationToken
        );

        List<ModerationActionLog> items =
        [
            .. records.Select(r =>
            {
                ModerationActionData data =
                    JsonSerializer.Deserialize<ModerationActionData>(r.Data)
                    ?? new ModerationActionData();
                return new ModerationActionLog(
                    r.Id.ToString(),
                    data.Action,
                    r.UserId,
                    usernamesByTwitchId.GetValueOrDefault(r.UserId, r.UserId),
                    data.TargetUserId,
                    data.TargetUsername,
                    data.Reason,
                    data.DurationSeconds,
                    r.CreatedAt,
                    data.Provider
                );
            }),
        ];

        return Result.Success(
            new PagedList<ModerationActionLog>(items, pagination.Page, pagination.PageSize, total)
        );
    }

    // ─── Helpers ─────────────────────────────────────────────────────────────

    // The streamer (every channel and linked account) and the bot can never be banned or timed out, on any
    // platform. A local record would also be a fake the dashboard's banned list then displays. Twitch 400s
    // the broadcaster itself, but YouTube and Kick do not, and nothing protects the bot anywhere.
    private async Task<Result> EnsureTargetIsModeratableAsync(
        Guid tenantId,
        string targetUserId,
        string action,
        CancellationToken cancellationToken
    )
    {
        string provider = await ResolveProviderAsync(tenantId, cancellationToken);
        return await ProtectedAccounts.EnsureNotProtectedAsync(
            _db,
            tenantId,
            provider,
            targetUserId,
            action == "ban" ? "banned" : "timed out",
            cancellationToken
        );
    }

    // The dashboard moderation surface acts AS THE OPERATOR, so every Helix call needs the RAW Twitch id of the
    // channel being moderated (never a tenant Guid) as broadcaster_id. Resolve it from the tenant once and reuse it.
    // A Twitch-only tool on a YouTube or Kick channel says so (NOT_SUPPORTED, 409) instead of the misleading
    // "channel not found" a missing Twitch id used to give.
    private async Task<Result<string>> ResolveBroadcasterTwitchIdAsync(
        Guid tenantId,
        CancellationToken cancellationToken
    )
    {
        string? broadcasterTwitchId = await _db
            .Channels.Where(c => c.Id == tenantId)
            .Select(c => c.TwitchChannelId)
            .FirstOrDefaultAsync(cancellationToken);
        if (!string.IsNullOrEmpty(broadcasterTwitchId))
            return Result.Success(broadcasterTwitchId);

        string provider = await ResolveProviderAsync(tenantId, cancellationToken);
        return provider switch
        {
            AuthEnums.Platform.Twitch => Errors.ChannelNotFound<string>(tenantId.ToString()),
            _ => Result.Failure<string>(
                $"This moderation tool is only available on Twitch, not on {ChannelPlatformModerator.DisplayName(provider)}.",
                "NOT_SUPPORTED"
            ),
        };
    }

    // The channel's own platform. A missing channel reads as Twitch, so the Twitch path keeps its own errors.
    private async Task<string> ResolveProviderAsync(
        Guid tenantId,
        CancellationToken cancellationToken
    )
    {
        string? provider = await _db
            .Channels.Where(c => c.Id == tenantId)
            .Select(c => c.Provider)
            .FirstOrDefaultAsync(cancellationToken);

        return string.IsNullOrEmpty(provider) ? AuthEnums.Platform.Twitch : provider;
    }

    // Enforce-then-record on a non-Twitch platform: the action is logged only once the platform applied it.
    private async Task<Result<ModerationActionResult>> RecordWhenAppliedAsync(
        Result applied,
        string provider,
        Guid tenantId,
        string action,
        string targetUserId,
        string? reason,
        int? durationSeconds,
        string? moderatorId,
        CancellationToken cancellationToken
    )
    {
        if (applied.IsFailure)
            return applied.WithValue<ModerationActionResult>(default!);

        return await ModerationActionRecord.WriteAsync(
            _db,
            tenantId,
            action,
            provider,
            targetUserId,
            reason,
            durationSeconds,
            moderatorId,
            cancellationToken
        );
    }

    // Only for an action Twitch itself applied; every other platform goes through RecordWhenAppliedAsync.
    private Task<Result<ModerationActionResult>> RecordActionAsync(
        Guid tenantId,
        string action,
        string targetUserId,
        string? reason,
        int? durationSeconds,
        string? moderatorId,
        CancellationToken cancellationToken
    ) =>
        ModerationActionRecord.WriteAsync(
            _db,
            tenantId,
            action,
            AuthEnums.Platform.Twitch,
            targetUserId,
            reason,
            durationSeconds,
            moderatorId,
            cancellationToken
        );

    public async Task<Result<AutomodConfigDto>> GetAutomodConfigAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<AutomodConfigDto>(broadcasterId);

        // The streamer sets this once for every linked chat, so the owner's rows are read past the tenant filter.
        Guid ownerChannelId = await ConfigOwner.ResolveAsync(
            _registry,
            _db,
            tenantId,
            cancellationToken
        );
        List<Record> rules = await _db
            .Records.IgnoreQueryFilters()
            .Where(r =>
                r.BroadcasterId == ownerChannelId
                && r.DeletedAt == null
                && r.RecordType == RuleRecordType
                && (
                    r.Data.Contains("\"link_filter\"")
                    || r.Data.Contains("\"caps_filter\"")
                    || r.Data.Contains("\"banned_phrases\"")
                    || r.Data.Contains("\"emote_spam\"")
                )
            )
            .ToListAsync(cancellationToken);

        AutomodLinkFilterDto linkFilter = new(false, []);
        AutomodCapsFilterDto capsFilter = new(false, 70);
        AutomodBannedPhrasesDto bannedPhrases = new(false, []);
        AutomodEmoteSpamDto emoteSpam = new(false, 10);

        foreach (Record rule in rules)
        {
            // A single corrupt/legacy row (unparseable JSON, or a setting stored in an unexpected shape) must
            // degrade to that filter's default — never bubble an exception up as an unhandled 500 for the whole
            // config read. This endpoint reads only persisted rows (no Helix), so the sole failure mode is bad
            // stored data; the safe accessors below fold every such case back to the default.
            ModerationRuleData? data = TryDeserializeRule(rule, tenantId);
            if (data is null)
                continue;

            Dictionary<string, object?> settings = data.Settings;

            switch (data.Type)
            {
                case "link_filter":
                    linkFilter = new(data.IsEnabled, ReadStringList(settings, "whitelist"));
                    break;

                case "caps_filter":
                    capsFilter = new(data.IsEnabled, ReadInt(settings, "threshold", 70));
                    break;

                case "banned_phrases":
                    bannedPhrases = new(data.IsEnabled, ReadStringList(settings, "phrases"));
                    break;

                case "emote_spam":
                    emoteSpam = new(data.IsEnabled, ReadInt(settings, "maxEmotes", 10));
                    break;
            }
        }

        return Result.Success(
            new AutomodConfigDto(linkFilter, capsFilter, bannedPhrases, emoteSpam)
        );
    }

    /// <summary>
    /// Deserializes one persisted automod rule, returning <c>null</c> (and logging a warning) instead of throwing
    /// when the stored data is not valid JSON. Keeps <see cref="GetAutomodConfigAsync"/> resilient to a single
    /// corrupt row rather than failing the whole read.
    /// </summary>
    private ModerationRuleData? TryDeserializeRule(Record rule, Guid tenantId)
    {
        try
        {
            return JsonSerializer.Deserialize<ModerationRuleData>(rule.Data)
                ?? new ModerationRuleData();
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(
                ex,
                "Skipping automod rule {RecordId} for channel {Channel}: stored data is not valid JSON.",
                rule.Id,
                tenantId
            );
            return null;
        }
    }

    /// <summary>
    /// Reads an <see cref="int"/> setting, falling back to <paramref name="fallback"/> when the key is missing or
    /// the stored value is not a JSON number that fits an <see cref="int"/> (e.g. a string, a decimal, or overflow).
    /// </summary>
    private static int ReadInt(Dictionary<string, object?> settings, string key, int fallback) =>
        settings.TryGetValue(key, out object? value)
        && value is JsonElement { ValueKind: JsonValueKind.Number } el
        && el.TryGetInt32(out int parsed)
            ? parsed
            : fallback;

    /// <summary>
    /// Reads a list-of-strings setting, falling back to an empty list when the key is missing or the stored value
    /// is not a JSON array; non-string array elements are skipped.
    /// </summary>
    private static List<string> ReadStringList(Dictionary<string, object?> settings, string key) =>
        settings.TryGetValue(key, out object? value)
        && value is JsonElement { ValueKind: JsonValueKind.Array } el
            ?
            [
                .. el.EnumerateArray()
                    .Where(e => e.ValueKind == JsonValueKind.String)
                    .Select(e => e.GetString() ?? "")
                    .Where(s => s != ""),
            ]
            : [];

    /// <summary>
    /// <c>ExecuteUpdateAsync</c> bypasses the change tracker, so a <c>Record</c> instance already tracked in
    /// this <see cref="_db"/> (e.g. one just inserted by an earlier iteration of the loop in
    /// <see cref="SaveAutomodConfigAsync"/>, still tracked after <c>SaveChangesAsync</c>) would otherwise keep
    /// serving its stale pre-update <c>Data</c> to the final <see cref="GetAutomodConfigAsync"/> read-back at
    /// the end of that same call — EF's identity map always prefers the tracked instance over a fresh row.
    /// Mirrors <c>CurrencyAccountService.SyncWithoutPersisting</c>: rewrite the tracked entry's ORIGINAL value
    /// to the freshly-written value (not <c>IsModified = false</c> alone, and not <c>EntityState.Unchanged</c>,
    /// which would only revert CurrentValue) and clear the modified flag, so CurrentValue reflects what this
    /// call itself just persisted without re-queuing a redundant write on the next <c>SaveChangesAsync</c>.
    /// </summary>
    private void SyncTrackedRecordAfterExecuteUpdate(int recordId, string updatedDataJson)
    {
        if (_db is not DbContext dbContext)
            return;

        Record? tracked = dbContext
            .ChangeTracker.Entries<Record>()
            .FirstOrDefault(e => e.Entity.Id == recordId)
            ?.Entity;
        if (tracked is null)
            return;

        EntityEntry<Record> entry = dbContext.Entry(tracked);
        PropertyEntry<Record, string> dataProperty = entry.Property(r => r.Data);
        dataProperty.CurrentValue = updatedDataJson;
        dataProperty.OriginalValue = updatedDataJson;
        dataProperty.IsModified = false;
    }

    public async Task<Result<AutomodConfigDto>> SaveAutomodConfigAsync(
        string broadcasterId,
        AutomodConfigDto config,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<AutomodConfigDto>(broadcasterId);

        bool channelExists = await _db.Channels.AnyAsync(c => c.Id == tenantId, cancellationToken);
        if (!channelExists)
            return Errors.ChannelNotFound<AutomodConfigDto>(broadcasterId);

        // Chat links are compared by host, so a pasted address is stored as its host.
        List<string> allowedHosts = config
            .LinkFilter.Whitelist.Where(entry => !string.IsNullOrWhiteSpace(entry))
            .Select(LinkPolicy.HostOf)
            .Distinct()
            .ToList();
        string? invalidHost = new LinkPolicy { AllowedDomains = allowedHosts }.FindError();
        if (invalidHost is not null)
            return Result.Failure<AutomodConfigDto>(invalidHost, "VALIDATION_FAILED");

        (string type, bool enabled, Dictionary<string, object?> settings)[] automodRules =
        [
            ("link_filter", config.LinkFilter.Enabled, new() { ["whitelist"] = allowedHosts }),
            (
                "caps_filter",
                config.CapsFilter.Enabled,
                new() { ["threshold"] = config.CapsFilter.Threshold }
            ),
            (
                "banned_phrases",
                config.BannedPhrases.Enabled,
                new() { ["phrases"] = config.BannedPhrases.Phrases }
            ),
            (
                "emote_spam",
                config.EmoteSpam.Enabled,
                new() { ["maxEmotes"] = config.EmoteSpam.MaxEmotes }
            ),
        ];

        foreach ((string type, bool enabled, Dictionary<string, object?> settings) in automodRules)
        {
            string typeJson = $"\"{type}\"";
            Record? existing = await _db
                .Records.Where(r =>
                    r.BroadcasterId == tenantId
                    && r.RecordType == RuleRecordType
                    && r.Data.Contains(typeJson)
                )
                // Read without tracking: the update below is a targeted ExecuteUpdateAsync (see comment
                // there), not a tracked SaveChangesAsync write, so there is nothing for the change tracker
                // to do with this instance beyond serving as the optimistic-concurrency snapshot.
                .AsNoTracking()
                .FirstOrDefaultAsync(cancellationToken);

            if (existing is not null)
            {
                ModerationRuleData ruleData =
                    JsonSerializer.Deserialize<ModerationRuleData>(existing.Data)
                    ?? new ModerationRuleData();
                ruleData.IsEnabled = enabled;
                ruleData.Settings = settings;
                string updatedDataJson = JsonSerializer.Serialize(ruleData);

                // Optimistic concurrency guard (same shape as CurrencyAccountService.AppendAsync): the
                // `Record` table is shared by many unrelated RecordTypes, so marking its `Data` column as
                // a blanket EF concurrency token would gate every other writer's SaveChangesAsync too. This
                // conditional ExecuteUpdateAsync scopes the guard to only this row, and only this write —
                // it only overwrites if `Data` still equals the snapshot this method read, so a second
                // save that raced the read-modify-write window (two mods editing AutoMod settings at once)
                // gets 0 affected rows instead of silently clobbering the other save's write.
                int updatedRows = await _db
                    .Records.Where(r => r.Id == existing.Id && r.Data == existing.Data)
                    .ExecuteUpdateAsync(
                        setters =>
                            setters
                                .SetProperty(r => r.Data, updatedDataJson)
                                .SetProperty(r => r.UpdatedAt, _clock.GetUtcNow().UtcDateTime),
                        cancellationToken
                    );

                if (updatedRows == 0)
                    return Result.Failure<AutomodConfigDto>(
                        "The AutoMod configuration changed while you were editing it. Reload and try again.",
                        "CONCURRENCY_CONFLICT"
                    );

                SyncTrackedRecordAfterExecuteUpdate(existing.Id, updatedDataJson);
            }
            else
            {
                _db.Records.Add(
                    new()
                    {
                        BroadcasterId = tenantId,
                        RecordType = RuleRecordType,
                        Data = JsonSerializer.Serialize(
                            new ModerationRuleData
                            {
                                Name = type,
                                Type = type,
                                Action = "delete",
                                IsEnabled = enabled,
                                Settings = settings,
                            }
                        ),
                        UserId = broadcasterId,
                    }
                );
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
        await PublishConfigChangedAsync(
            tenantId,
            "automod",
            entityId: null,
            "updated",
            cancellationToken
        );

        return await GetAutomodConfigAsync(broadcasterId, cancellationToken);
    }

    public async Task<Result<List<BannedUserDto>>> GetBannedUsersAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<List<BannedUserDto>>(broadcasterId);

        List<BannedUserDto> banned = [];
        // A YouTube channel has no Twitch list; its bans are the ones in the bot's own ledger.
        string provider = await ResolveProviderAsync(tenantId, cancellationToken);
        if (provider != AuthEnums.Platform.YouTube)
        {
            Result<List<BannedUserDto>> twitch = await ReadTwitchBansAsync(
                tenantId,
                cancellationToken
            );
            if (twitch.IsFailure)
                return twitch;
            banned.AddRange(twitch.Value);
        }

        banned.AddRange(await ReadYouTubeBansAsync(tenantId, cancellationToken));

        return Result.Success(banned.OrderByDescending(b => b.BannedAt).ToList());
    }

    private async Task<Result<List<BannedUserDto>>> ReadTwitchBansAsync(
        Guid tenantId,
        CancellationToken cancellationToken
    )
    {
        // Read the LIVE banned list from Twitch, not just the bans the bot itself recorded — a viewer banned
        // through Twitch's own UI or by another moderator must appear here too, and Twitch's payload carries the
        // real reason, moderator and timestamp. Unlike the write/other-read paths, this stays on the BROADCASTER
        // token: Twitch's Get Banned Users requires broadcaster_id == the token's user and takes no moderator_id, so
        // it cannot be delegated to the operator. A channel with a stale/absent broadcaster connection surfaces an
        // honest error, never a silently-empty "no bans" list.
        List<BannedUserDto> banned = [];
        string? cursor = null;
        int pageGuard = 0;
        do
        {
            Result<TwitchPage<TwitchBannedUser>> page = await _moderation.GetBannedUsersAsync(
                tenantId,
                new(After: cursor),
                cancellationToken
            );
            if (page.IsFailure)
                return Result.Failure<List<BannedUserDto>>(
                    page.ErrorMessage ?? "Twitch rejected the banned-users read.",
                    page.ErrorCode ?? "TWITCH_ERROR",
                    errorData: page.ErrorData
                );

            foreach (TwitchBannedUser user in page.Value.Items)
            {
                // Get Banned Users returns permanent bans AND active timeouts (timeouts carry ExpiresAt). The
                // dashboard's banned-users list is permanent bans only; transient timeouts live in the action log.
                if (user.ExpiresAt is not null)
                    continue;

                banned.Add(
                    new(
                        user.UserId,
                        string.IsNullOrEmpty(user.UserName) ? user.UserLogin : user.UserName,
                        string.IsNullOrEmpty(user.Reason) ? null : user.Reason,
                        string.IsNullOrEmpty(user.ModeratorName) switch
                        {
                            true => user.ModeratorLogin,
                            false => user.ModeratorName,
                        },
                        user.CreatedAt.UtcDateTime,
                        AuthEnums.Platform.Twitch
                    )
                );
            }

            cursor = page.Value.NextCursor;
        } while (!string.IsNullOrEmpty(cursor) && ++pageGuard < 100);

        return Result.Success(banned);
    }

    // YouTube has no "list the bans" method, so the ledger of the bot's own bans is the whole list. The rows may
    // belong to the channel's YouTube tenant, so the read names both ids instead of the ambient tenant filter.
    private IQueryable<YouTubeLiveChatBan> YouTubeBansOf(Guid tenantId) =>
        _db
            .YouTubeLiveChatBans.IgnoreQueryFilters()
            .Where(b =>
                (b.BroadcasterId == tenantId || b.PrimaryBroadcasterId == tenantId)
                && b.DeletedAt == null
            );

    private async Task<Guid?> FindYouTubeBanTenantAsync(
        Guid tenantId,
        string bannedChannelId,
        CancellationToken cancellationToken
    ) =>
        await YouTubeBansOf(tenantId)
            .Where(b => b.BannedChannelId == bannedChannelId)
            .Select(b => (Guid?)b.BroadcasterId)
            .FirstOrDefaultAsync(cancellationToken);

    private async Task<List<BannedUserDto>> ReadYouTubeBansAsync(
        Guid tenantId,
        CancellationToken cancellationToken
    )
    {
        List<YouTubeLiveChatBan> rows = await YouTubeBansOf(tenantId)
            .Where(b => b.BanType == "permanent")
            .ToListAsync(cancellationToken);
        List<string> channelIds = [.. rows.Select(b => b.BannedChannelId).Distinct()];
        Dictionary<string, string> names = await _db
            .UserIdentities.Where(i =>
                i.Provider == AuthEnums.Platform.YouTube && channelIds.Contains(i.ProviderUserId)
            )
            .ToDictionaryAsync(
                i => i.ProviderUserId,
                i => i.ProviderDisplayName ?? i.ProviderUsername,
                cancellationToken
            );

        return
        [
            .. rows.GroupBy(b => b.BannedChannelId)
                .Select(group => new BannedUserDto(
                    group.Key,
                    names.GetValueOrDefault(group.Key, group.Key),
                    Reason: null,
                    BannedBy: string.Empty,
                    group.Max(b => b.CreatedAt),
                    AuthEnums.Platform.YouTube
                )),
        ];
    }

    public async Task<Result<List<string>>> GetBlockedTermsAsync(
        string broadcasterId,
        Guid operatorUserId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<List<string>>(broadcasterId);

        Result<string> broadcaster = await ResolveBroadcasterTwitchIdAsync(
            tenantId,
            cancellationToken
        );
        if (broadcaster.IsFailure)
            return broadcaster.WithValue<List<string>>(default!);

        Result<List<TwitchBlockedTerm>> terms = await ReadAllBlockedTermsAsync(
            operatorUserId,
            broadcaster.Value,
            cancellationToken
        );
        if (terms.IsFailure)
            return terms.ToTyped<List<string>>();

        return Result.Success(terms.Value.Select(term => term.Text).ToList());
    }

    public async Task<Result<List<string>>> AddBlockedTermAsync(
        string broadcasterId,
        Guid operatorUserId,
        string text,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<List<string>>(broadcasterId);
        if (string.IsNullOrWhiteSpace(text))
            return Result.Failure<List<string>>(
                "A blocked term can't be empty.",
                "VALIDATION_FAILED"
            );

        Result<string> broadcaster = await ResolveBroadcasterTwitchIdAsync(
            tenantId,
            cancellationToken
        );
        if (broadcaster.IsFailure)
            return broadcaster.WithValue<List<string>>(default!);

        // Add the term ON TWITCH as the OPERATOR — the block list is Twitch's, so a dashboard-added term that never
        // reached Helix would be a phantom control. Twitch owns validation (length, wildcard rules) and reports it
        // back; the operator's own token means it works on any channel they moderate.
        Result<TwitchBlockedTerm> added = await _moderation.AddBlockedTermAsOperatorAsync(
            operatorUserId,
            broadcaster.Value,
            text.Trim(),
            cancellationToken
        );
        if (added.IsFailure)
            return added.ToTyped<List<string>>();

        await PublishConfigChangedAsync(
            tenantId,
            "blocked-terms",
            added.Value.Id,
            "created",
            cancellationToken
        );
        return await GetBlockedTermsAsync(broadcasterId, operatorUserId, cancellationToken);
    }

    public async Task<Result<List<string>>> RemoveBlockedTermAsync(
        string broadcasterId,
        Guid operatorUserId,
        string text,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<List<string>>(broadcasterId);

        Result<string> broadcaster = await ResolveBroadcasterTwitchIdAsync(
            tenantId,
            cancellationToken
        );
        if (broadcaster.IsFailure)
            return broadcaster.WithValue<List<string>>(default!);

        // Helix removes a blocked term by its id, but the dashboard only knows the text the moderator sees.
        // Resolve the current list, then delete every entry whose text matches (Twitch permits duplicates). Both the
        // read and the deletes ride the OPERATOR's own token, so they work on any channel they moderate.
        Result<List<TwitchBlockedTerm>> current = await ReadAllBlockedTermsAsync(
            operatorUserId,
            broadcaster.Value,
            cancellationToken
        );
        if (current.IsFailure)
            return current.ToTyped<List<string>>();

        List<TwitchBlockedTerm> matches =
        [
            .. current.Value.Where(term =>
                string.Equals(term.Text, text, StringComparison.OrdinalIgnoreCase)
            ),
        ];

        // Already absent → idempotent success returning the unchanged list (no needless Helix round-trip).
        if (matches.Count == 0)
            return Result.Success(current.Value.Select(term => term.Text).ToList());

        foreach (TwitchBlockedTerm term in matches)
        {
            Result removal = await _moderation.RemoveBlockedTermAsOperatorAsync(
                operatorUserId,
                broadcaster.Value,
                term.Id,
                cancellationToken
            );
            if (removal.IsFailure)
                return removal.ToTyped<List<string>>();
        }

        await PublishConfigChangedAsync(
            tenantId,
            "blocked-terms",
            text,
            "deleted",
            cancellationToken
        );
        return await GetBlockedTermsAsync(broadcasterId, operatorUserId, cancellationToken);
    }

    public async Task<Result<bool>> GetShieldModeAsync(
        string broadcasterId,
        Guid operatorUserId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<bool>(broadcasterId);

        Result<string> broadcaster = await ResolveBroadcasterTwitchIdAsync(
            tenantId,
            cancellationToken
        );
        if (broadcaster.IsFailure)
            return broadcaster.WithValue<bool>(default!);

        Result<TwitchShieldModeStatus> status =
            await _moderation.GetShieldModeStatusAsOperatorAsync(
                operatorUserId,
                broadcaster.Value,
                cancellationToken
            );
        if (status.IsFailure)
            return status.ToTyped<bool>();

        return Result.Success(status.Value.IsActive);
    }

    public async Task<Result<bool>> SetShieldModeAsync(
        string broadcasterId,
        Guid operatorUserId,
        bool isActive,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<bool>(broadcasterId);

        Result<string> broadcaster = await ResolveBroadcasterTwitchIdAsync(
            tenantId,
            cancellationToken
        );
        if (broadcaster.IsFailure)
            return broadcaster.WithValue<bool>(default!);

        // Toggle Shield Mode ON TWITCH as the OPERATOR — storing the flag locally without calling Helix (the
        // previous behavior) was a cosmetic switch that never armed the real protection. Twitch returns the applied
        // state; the operator's own token means it works on any channel they moderate.
        Result<TwitchShieldModeStatus> updated =
            await _moderation.UpdateShieldModeStatusAsOperatorAsync(
                operatorUserId,
                broadcaster.Value,
                isActive,
                cancellationToken
            );
        if (updated.IsFailure)
            return updated.ToTyped<bool>();

        await PublishConfigChangedAsync(
            tenantId,
            "moderation-rules",
            "shield-mode",
            "updated",
            cancellationToken
        );
        return Result.Success(updated.Value.IsActive);
    }

    // The unban-request statuses Twitch's Get Unban Requests accepts; anything else 400s, so reject it locally
    // with a clear message rather than forwarding a doomed request.
    private static readonly HashSet<string> UnbanRequestStatuses = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        "pending",
        "approved",
        "denied",
        "acknowledged",
        "canceled",
    };

    public async Task<Result<List<UnbanRequestDto>>> GetUnbanRequestsAsync(
        string broadcasterId,
        Guid operatorUserId,
        string status,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<List<UnbanRequestDto>>(broadcasterId);
        if (!UnbanRequestStatuses.Contains(status))
            return Result.Failure<List<UnbanRequestDto>>(
                $"Unknown unban-request status '{status}'. Valid: {string.Join(", ", UnbanRequestStatuses)}.",
                "VALIDATION_FAILED"
            );

        Result<string> broadcaster = await ResolveBroadcasterTwitchIdAsync(
            tenantId,
            cancellationToken
        );
        if (broadcaster.IsFailure)
            return broadcaster.WithValue<List<UnbanRequestDto>>(default!);

        List<UnbanRequestDto> requests = [];
        string? cursor = null;
        int pageGuard = 0;
        do
        {
            Result<TwitchPage<TwitchUnbanRequest>> page =
                await _moderation.GetUnbanRequestsAsOperatorAsync(
                    operatorUserId,
                    broadcaster.Value,
                    status,
                    new(After: cursor),
                    cancellationToken
                );
            if (page.IsFailure)
                return Result.Failure<List<UnbanRequestDto>>(
                    page.ErrorMessage ?? "Twitch rejected the unban-requests read.",
                    page.ErrorCode ?? "TWITCH_ERROR",
                    errorData: page.ErrorData
                );

            requests.AddRange(page.Value.Items.Select(ToDto));
            cursor = page.Value.NextCursor;
        } while (!string.IsNullOrEmpty(cursor) && ++pageGuard < 100);

        return Result.Success(requests);
    }

    public async Task<Result<UnbanRequestDto>> ResolveUnbanRequestAsync(
        string broadcasterId,
        Guid operatorUserId,
        string unbanRequestId,
        bool approve,
        bool confirm,
        string? note,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<UnbanRequestDto>(broadcasterId);

        // Approving reverses a ban instantly and irreversibly from the dashboard's side — an accidental click
        // must never carry it out. No Twitch call is made until the caller explicitly confirms intent. Denial
        // carries no such risk and needs no confirmation.
        if (approve && !confirm)
            return Result.Failure<UnbanRequestDto>(
                "Approving an unban request requires explicit confirmation.",
                "CONFIRMATION_REQUIRED"
            );

        Result<string> broadcaster = await ResolveBroadcasterTwitchIdAsync(
            tenantId,
            cancellationToken
        );
        if (broadcaster.IsFailure)
            return broadcaster.WithValue<UnbanRequestDto>(default!);

        // Twitch's Resolve Unban Request takes the terminal status verbatim — approving lifts the ban, denying
        // leaves it. The write actually happens on Twitch as the OPERATOR (moderator_id = operator), so it is
        // attributed to them and works on any channel they moderate; we return the resolved request Twitch echoes
        // back.
        string resolvedStatus = approve ? "approved" : "denied";
        Result<TwitchUnbanRequest> resolved = await _moderation.ResolveUnbanRequestAsOperatorAsync(
            operatorUserId,
            broadcaster.Value,
            unbanRequestId,
            resolvedStatus,
            note,
            cancellationToken
        );
        if (resolved.IsFailure)
            return resolved.ToTyped<UnbanRequestDto>();

        await PublishConfigChangedAsync(
            tenantId,
            "unban-requests",
            unbanRequestId,
            approve ? "approved" : "denied",
            cancellationToken
        );
        return Result.Success(ToDto(resolved.Value));
    }

    private static UnbanRequestDto ToDto(TwitchUnbanRequest request) =>
        new(
            request.Id,
            request.UserId,
            request.UserLogin,
            request.UserName,
            request.Text,
            request.Status,
            request.CreatedAt.UtcDateTime,
            request.ResolvedAt?.UtcDateTime,
            // Twitch omits the resolving moderator + note until the request is resolved.
            string.IsNullOrEmpty(request.ModeratorName) switch
            {
                true => null,
                false => request.ModeratorName,
            },
            string.IsNullOrEmpty(request.ResolutionText) ? null : request.ResolutionText
        );

    public async Task<Result<ModerationActionResult>> WarnUserAsync(
        string broadcasterId,
        Guid operatorUserId,
        string targetUserId,
        string reason,
        string? moderatorId = null,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<ModerationActionResult>(broadcasterId);
        if (string.IsNullOrWhiteSpace(reason))
            return Result.Failure<ModerationActionResult>(
                "A warning needs a reason.",
                "VALIDATION_FAILED"
            );

        Result<string> broadcaster = await ResolveBroadcasterTwitchIdAsync(
            tenantId,
            cancellationToken
        );
        if (broadcaster.IsFailure)
            return broadcaster.WithValue<ModerationActionResult>(default!);

        // Warn on Twitch FIRST; only record it to the mod log once Twitch actually issued the warning — the same
        // enforce-then-record discipline as ban/timeout, so a warning Twitch rejected never shows up as history. The
        // warning is signed with the OPERATOR's own token (moderator_id = operator), so Twitch attributes it to them
        // and it works on any channel they moderate.
        Result<TwitchWarningResult> warned = await _moderation.WarnChatUserAsOperatorAsync(
            operatorUserId,
            broadcaster.Value,
            targetUserId,
            reason,
            cancellationToken
        );
        if (warned.IsFailure)
            return Result.Failure<ModerationActionResult>(
                warned.ErrorMessage ?? "Twitch rejected the warning.",
                warned.ErrorCode ?? "TWITCH_ERROR",
                errorData: warned.ErrorData
            );

        return await RecordActionAsync(
            tenantId,
            "warn",
            targetUserId,
            reason,
            null,
            moderatorId,
            cancellationToken
        );
    }

    // The suspicious-user statuses Twitch's Add Suspicious Status accepts. The dashboard sends them lowercase, but
    // Twitch only accepts ACTIVE_MONITORING / RESTRICTED and answers anything else with 400.
    private static readonly HashSet<string> SuspiciousStatuses = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        "active_monitoring",
        "restricted",
    };

    public async Task<Result<SuspiciousStatusDto>> SetSuspiciousStatusAsync(
        string broadcasterId,
        Guid operatorUserId,
        string targetUserId,
        string status,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<SuspiciousStatusDto>(broadcasterId);
        if (!SuspiciousStatuses.Contains(status))
            return Result.Failure<SuspiciousStatusDto>(
                $"Unknown suspicious status '{status}'. Valid: active_monitoring, restricted.",
                "VALIDATION_FAILED"
            );

        Result<string> broadcaster = await ResolveBroadcasterTwitchIdAsync(
            tenantId,
            cancellationToken
        );
        if (broadcaster.IsFailure)
            return broadcaster.WithValue<SuspiciousStatusDto>(default!);

        Result allowed = await ProtectedAccounts.EnsureNotProtectedAsync(
            _db,
            tenantId,
            AuthEnums.Platform.Twitch,
            targetUserId,
            "restricted or monitored",
            cancellationToken
        );
        if (allowed.IsFailure)
            return allowed.WithValue<SuspiciousStatusDto>(default!);

        // Flag the user on Twitch as the OPERATOR (moderator_id = operator), so it is attributed to them and works
        // on any channel they moderate.
        Result<TwitchSuspiciousUserStatus> applied =
            await _moderation.AddSuspiciousStatusAsOperatorAsync(
                operatorUserId,
                broadcaster.Value,
                targetUserId,
                status.ToUpperInvariant(),
                cancellationToken
            );
        if (applied.IsFailure)
            return applied.ToTyped<SuspiciousStatusDto>();

        return Result.Success(await KeepFlagAsync(tenantId, applied.Value, cancellationToken));
    }

    public async Task<Result<SuspiciousStatusDto>> ClearSuspiciousStatusAsync(
        string broadcasterId,
        Guid operatorUserId,
        string targetUserId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<SuspiciousStatusDto>(broadcasterId);

        Result<string> broadcaster = await ResolveBroadcasterTwitchIdAsync(
            tenantId,
            cancellationToken
        );
        if (broadcaster.IsFailure)
            return broadcaster.WithValue<SuspiciousStatusDto>(default!);

        // Clear the flag on Twitch as the OPERATOR (moderator_id = operator), so it works on any channel they
        // moderate.
        Result<TwitchSuspiciousUserStatus> cleared =
            await _moderation.RemoveSuspiciousStatusAsOperatorAsync(
                operatorUserId,
                broadcaster.Value,
                targetUserId,
                cancellationToken
            );
        if (cleared.IsFailure)
            return cleared.ToTyped<SuspiciousStatusDto>();

        return Result.Success(await KeepFlagAsync(tenantId, cleared.Value, cancellationToken));
    }

    public async Task<Result<SuspiciousFlagDto>> GetSuspiciousFlagAsync(
        string broadcasterId,
        string targetUserId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<SuspiciousFlagDto>(broadcasterId);

        string status = await _suspiciousFlags.GetAsync(tenantId, targetUserId, cancellationToken);
        return Result.Success(new SuspiciousFlagDto(targetUserId, status));
    }

    /// <summary>Stores the flag Twitch answered with, so the next read shows it without waiting for Twitch's event.</summary>
    private async Task<SuspiciousStatusDto> KeepFlagAsync(
        Guid tenantId,
        TwitchSuspiciousUserStatus answer,
        CancellationToken cancellationToken
    )
    {
        string status = LowTrustStatuses.Normalize(answer.Status);
        await _suspiciousFlags.ApplyAsync(
            tenantId,
            answer.UserId,
            status,
            banEvasionEvaluation: null,
            cancellationToken
        );
        return new(answer.UserId, status, answer.Types, answer.UpdatedAt.UtcDateTime);
    }

    public async Task<Result<UserModerationContextDto>> GetUserContextAsync(
        string broadcasterId,
        string targetTwitchUserId,
        string platform = AuthEnums.Platform.Twitch,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<UserModerationContextDto>(broadcasterId);

        User? target = await _db.UsersOnPlatform(platform, targetTwitchUserId)
            .FirstOrDefaultAsync(cancellationToken);
        Guid? targetPersonId = target?.Id;

        List<Record> records = await _db
            .Records.Where(r => r.BroadcasterId == tenantId && r.RecordType == ActionRecordType)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync(cancellationToken);

        // Filter (in memory) to the actions whose recorded target is this viewer. These are the bot's OWN recorded
        // actions — not Twitch's complete history — and the DTO's doc is explicit about that distinction.
        List<(Record Record, ModerationActionData Data)> forTarget =
        [
            .. records
                .Select(r =>
                    (
                        Record: r,
                        Data: JsonSerializer.Deserialize<ModerationActionData>(r.Data)
                            ?? new ModerationActionData()
                    )
                )
                .Where(entry =>
                    MayBeAbout(
                        entry.Data.Provider,
                        entry.Data.TargetUserId,
                        platform,
                        targetTwitchUserId
                    )
                ),
        ];

        Dictionary<string, string> moderatorNames = await ResolveUsernamesAsync(
            forTarget.Select(entry => entry.Record.UserId),
            cancellationToken
        );

        // Prefer the username the action snapshotted; fall back to the person's own user row.
        string? username =
            forTarget
                .Select(entry => entry.Data.TargetUsername)
                .FirstOrDefault(name => !string.IsNullOrEmpty(name))
            ?? target?.DisplayName;

        int Count(string action) => forTarget.Count(entry => entry.Data.Action == action);

        List<ModerationActionLog> recent =
        [
            .. forTarget
                .Take(20)
                .Select(entry => new ModerationActionLog(
                    entry.Record.Id.ToString(),
                    entry.Data.Action,
                    entry.Record.UserId,
                    moderatorNames.GetValueOrDefault(entry.Record.UserId, entry.Record.UserId),
                    entry.Data.TargetUserId,
                    entry.Data.TargetUsername,
                    entry.Data.Reason,
                    entry.Data.DurationSeconds,
                    entry.Record.CreatedAt,
                    entry.Data.Provider
                )),
        ];

        // The viewer's bot-side standings (J.12) — the panel shows muted/shadowbanned/blacklisted inline.
        List<ModerationStandingDto> standings = await _db
            .ChannelModerationStandings.Where(s =>
                s.BroadcasterId == tenantId
                && s.Provider == platform
                && s.UserId == targetTwitchUserId
            )
            .Select(s => new ModerationStandingDto(
                s.UserId,
                s.Provider,
                s.Standing,
                s.Reason,
                s.UpdatedAt
            ))
            .ToListAsync(cancellationToken);

        // The J.4/J.5 projections — the EventSub-fed rollup + trust/heat pair, when the viewer has one.
        UserModerationHistorySummaryDto? history = await _db
            .UserModerationHistories.Where(h =>
                h.BroadcasterId == tenantId && h.SubjectUserId == targetPersonId
            )
            .Select(h => new UserModerationHistorySummaryDto(
                h.TimeoutCount,
                h.BanCount,
                h.WarningCount,
                h.MessagesDeletedCount,
                h.FirstSeenAt,
                h.LastActionAt,
                h.LastActionType
            ))
            .FirstOrDefaultAsync(cancellationToken);
        if (history is not null)
        {
            // The viewer card shows "warned" then "acknowledged": the newest warning row carries both times.
            var lastWarning = await _db
                .ModerationHistoryEntries.Where(e =>
                    e.BroadcasterId == tenantId
                    && e.SubjectUserId == targetPersonId
                    && e.ActionType == ModerationHistoryEntryKinds.Warn
                )
                .OrderByDescending(e => e.OccurredAt)
                .Select(e => new { e.OccurredAt, e.AcknowledgedAt })
                .FirstOrDefaultAsync(cancellationToken);
            if (lastWarning is not null)
                history = history with
                {
                    LastWarningAt = lastWarning.OccurredAt,
                    LastWarningAcknowledgedAt = lastWarning.AcknowledgedAt,
                };
        }
        UserTrustSummaryDto? trust = await _db
            .UserTrustScores.Where(s =>
                s.BroadcasterId == tenantId && s.SubjectUserId == targetPersonId
            )
            .Select(s => new UserTrustSummaryDto(s.TrustScore, s.HeatScore, s.ComputedAt))
            .FirstOrDefaultAsync(cancellationToken);
        // Absent row = no Twitch suspicious-user flag. Only Twitch has this flag.
        string lowTrustStatus =
            await _db
                .ChannelLowTrustStatuses.AsNoTracking()
                .Where(s =>
                    platform == AuthEnums.Platform.Twitch
                    && s.BroadcasterId == tenantId
                    && s.TwitchUserId == targetTwitchUserId
                )
                .Select(s => s.Status)
                .FirstOrDefaultAsync(cancellationToken)
            ?? LowTrustStatuses.None;

        return Result.Success(
            new UserModerationContextDto(
                targetTwitchUserId,
                username,
                Count("ban"),
                Count("timeout"),
                Count("warn"),
                Count("unban"),
                forTarget.Count > 0 ? forTarget[0].Data.Action : null,
                forTarget.Count > 0 ? forTarget[0].Record.CreatedAt : null,
                recent,
                standings,
                history,
                trust,
                lowTrustStatus
            )
        );
    }

    // ─── Bot-side moderation standing (J.12) ──────────────────────────────────

    public async Task<Result<ModerationStandingDto>> SetModerationStandingAsync(
        string broadcasterId,
        Guid operatorUserId,
        string targetUserId,
        string provider,
        string standing,
        string? reason,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<ModerationStandingDto>(broadcasterId);
        if (!ModerationStanding.IsValid(standing))
            return Result.Failure<ModerationStandingDto>(
                "Standing must be muted, shadowbanned, or blacklisted.",
                "VALIDATION_FAILED"
            );
        if (string.IsNullOrWhiteSpace(targetUserId) || string.IsNullOrWhiteSpace(provider))
            return Result.Failure<ModerationStandingDto>(
                "A target user id and its platform are required.",
                "VALIDATION_FAILED"
            );

        // The broadcaster can never be assigned a standing — the mirror of "the broadcaster can't be banned".
        bool isBroadcaster = await _db.Channels.AnyAsync(
            c =>
                c.Id == tenantId
                && (c.TwitchChannelId == targetUserId || c.ExternalChannelId == targetUserId),
            cancellationToken
        );
        if (isBroadcaster)
            return Result.Failure<ModerationStandingDto>(
                "The broadcaster cannot be muted, shadowbanned, or blacklisted.",
                "CONFLICT"
            );

        DateTime now = _clock.GetUtcNow().UtcDateTime;
        ChannelModerationStanding? row = await _db.ChannelModerationStandings.FirstOrDefaultAsync(
            s => s.BroadcasterId == tenantId && s.Provider == provider && s.UserId == targetUserId,
            cancellationToken
        );
        if (row is null)
        {
            row = new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = tenantId,
                Provider = provider,
                UserId = targetUserId,
                Standing = standing,
                Reason = reason,
                CreatedByUserId = operatorUserId,
                CreatedAt = now,
                UpdatedAt = now,
            };
            _db.ChannelModerationStandings.Add(row);
        }
        else
        {
            row.Standing = standing;
            row.Reason = reason;
            row.CreatedByUserId = operatorUserId;
            row.UpdatedAt = now;
        }
        await _db.SaveChangesAsync(cancellationToken);

        await AuditStandingChangeAsync(
            broadcasterId,
            targetUserId,
            $"standing set to {standing} ({provider})"
                + (string.IsNullOrWhiteSpace(reason) ? "" : $" — {reason}"),
            operatorUserId,
            provider,
            cancellationToken
        );
        await _registry.InvalidateModerationStandingsAsync(tenantId, cancellationToken);

        return Result.Success(
            new ModerationStandingDto(
                row.UserId,
                row.Provider,
                row.Standing,
                row.Reason,
                row.UpdatedAt
            )
        );
    }

    public async Task<Result> ClearModerationStandingAsync(
        string broadcasterId,
        Guid operatorUserId,
        string targetUserId,
        string provider,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound(broadcasterId);

        ChannelModerationStanding? row = await _db.ChannelModerationStandings.FirstOrDefaultAsync(
            s => s.BroadcasterId == tenantId && s.Provider == provider && s.UserId == targetUserId,
            cancellationToken
        );
        if (row is null)
            return Result.Failure("The user has no standing to clear.", "NOT_FOUND");

        _db.ChannelModerationStandings.Remove(row);
        await _db.SaveChangesAsync(cancellationToken);

        await AuditStandingChangeAsync(
            broadcasterId,
            targetUserId,
            $"standing cleared ({provider}, was {row.Standing})",
            operatorUserId,
            provider,
            cancellationToken
        );
        await _registry.InvalidateModerationStandingsAsync(tenantId, cancellationToken);

        return Result.Success();
    }

    /// <summary>The audit trail rides the existing notes surface — a system note per standing change.</summary>
    private async Task AuditStandingChangeAsync(
        string broadcasterId,
        string targetUserId,
        string text,
        Guid operatorUserId,
        string provider,
        CancellationToken ct
    )
    {
        Result<UserNoteDto> note = await AddUserNoteAsync(
            broadcasterId,
            targetUserId,
            new() { Content = text },
            operatorUserId.ToString(),
            provider,
            ct
        );
        if (note.IsFailure)
            _logger.LogWarning(
                "Standing audit note failed for {Target} in {Channel}: {Error}",
                targetUserId,
                broadcasterId,
                note.ErrorMessage
            );
    }

    // ─── User notes (mod panel) ────────────────────────────────────────────────
    // Stored in the shared Record table under RecordType "user_note" — the same pattern moderation rules and
    // actions already use — so notes need no dedicated entity/migration (a deliberate delta vs the J.3 UserNote
    // schema entity, consistent with how this service already persists moderation records).

    public async Task<Result<List<UserNoteDto>>> ListUserNotesAsync(
        string broadcasterId,
        string subjectTwitchUserId,
        string platform = AuthEnums.Platform.Twitch,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<List<UserNoteDto>>(broadcasterId);

        List<Record> records = await _db
            .Records.Where(r => r.BroadcasterId == tenantId && r.RecordType == NoteRecordType)
            .ToListAsync(cancellationToken);

        List<(Record Record, UserNoteData Data)> notes =
        [
            .. records
                .Select(r =>
                    (
                        Record: r,
                        Data: JsonSerializer.Deserialize<UserNoteData>(r.Data) ?? new UserNoteData()
                    )
                )
                .Where(entry =>
                    MayBeAbout(
                        entry.Data.SubjectPlatform,
                        entry.Data.SubjectTwitchUserId,
                        platform,
                        subjectTwitchUserId
                    )
                ),
        ];

        Dictionary<string, string> authorNames = await ResolveUsernamesAsync(
            notes.Select(entry => entry.Record.UserId),
            cancellationToken
        );

        List<UserNoteDto> dtos =
        [
            .. notes
                .OrderByDescending(entry => entry.Data.Pinned)
                .ThenByDescending(entry => entry.Record.CreatedAt)
                .Select(entry => ToDto(entry.Record, entry.Data, authorNames)),
        ];

        return Result.Success(dtos);
    }

    public async Task<Result<UserNoteDto>> AddUserNoteAsync(
        string broadcasterId,
        string subjectTwitchUserId,
        CreateUserNoteRequest request,
        string? authorId = null,
        string platform = AuthEnums.Platform.Twitch,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<UserNoteDto>(broadcasterId);

        Result<string> content = ValidateNoteContent(request.Content);
        if (content.IsFailure)
            return content.WithValue<UserNoteDto>(default!);

        bool channelExists = await _db.Channels.AnyAsync(c => c.Id == tenantId, cancellationToken);
        if (!channelExists)
            return Errors.ChannelNotFound<UserNoteDto>(broadcasterId);

        UserNoteData data = new()
        {
            SubjectTwitchUserId = subjectTwitchUserId,
            SubjectPlatform = platform,
            Content = content.Value,
            Pinned = request.Pinned,
        };
        Record record = new()
        {
            BroadcasterId = tenantId,
            RecordType = NoteRecordType,
            Data = JsonSerializer.Serialize(data),
            UserId = authorId ?? tenantId.ToString(),
        };
        _db.Records.Add(record);
        await _db.SaveChangesAsync(cancellationToken);
        await PublishConfigChangedAsync(
            tenantId,
            "user-notes",
            record.Id.ToString(),
            "created",
            cancellationToken
        );

        Dictionary<string, string> authorNames = await ResolveUsernamesAsync(
            [record.UserId],
            cancellationToken
        );
        return Result.Success(ToDto(record, data, authorNames));
    }

    public async Task<Result<UserNoteDto>> UpdateUserNoteAsync(
        string broadcasterId,
        int noteId,
        UpdateUserNoteRequest request,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.NotFound<UserNoteDto>("User note", noteId.ToString());

        Record? record = await _db.Records.FirstOrDefaultAsync(
            r => r.Id == noteId && r.BroadcasterId == tenantId && r.RecordType == NoteRecordType,
            cancellationToken
        );
        if (record is null)
            return Errors.NotFound<UserNoteDto>("User note", noteId.ToString());

        UserNoteData data =
            JsonSerializer.Deserialize<UserNoteData>(record.Data) ?? new UserNoteData();
        if (request.Content is not null)
        {
            Result<string> content = ValidateNoteContent(request.Content);
            if (content.IsFailure)
                return content.WithValue<UserNoteDto>(default!);
            data.Content = content.Value;
        }
        if (request.Pinned.HasValue)
            data.Pinned = request.Pinned.Value;

        record.Data = JsonSerializer.Serialize(data);
        await _db.SaveChangesAsync(cancellationToken);
        await PublishConfigChangedAsync(
            tenantId,
            "user-notes",
            record.Id.ToString(),
            "updated",
            cancellationToken
        );

        Dictionary<string, string> authorNames = await ResolveUsernamesAsync(
            [record.UserId],
            cancellationToken
        );
        return Result.Success(ToDto(record, data, authorNames));
    }

    public async Task<Result> DeleteUserNoteAsync(
        string broadcasterId,
        int noteId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Result.Failure($"User note '{noteId}' was not found.", "NOT_FOUND");

        Record? record = await _db.Records.FirstOrDefaultAsync(
            r => r.Id == noteId && r.BroadcasterId == tenantId && r.RecordType == NoteRecordType,
            cancellationToken
        );
        if (record is null)
            return Result.Failure($"User note '{noteId}' was not found.", "NOT_FOUND");

        _db.Records.Remove(record);
        await _db.SaveChangesAsync(cancellationToken);
        await PublishConfigChangedAsync(
            tenantId,
            "user-notes",
            record.Id.ToString(),
            "deleted",
            cancellationToken
        );
        return Result.Success();
    }

    // ─── Moderator roster ───────────────────────────────────────────────────────

    public async Task<Result<List<ModeratorDto>>> GetModeratorsAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound<List<ModeratorDto>>(broadcasterId);

        string provider = await ResolveProviderAsync(tenantId, cancellationToken);
        if (provider != AuthEnums.Platform.Twitch)
            return await _platformModerator.GetModeratorsAsync(
                tenantId,
                provider,
                cancellationToken
            );

        List<ModeratorDto> moderators = [];
        string? cursor = null;
        int pageGuard = 0;
        do
        {
            Result<TwitchPage<TwitchModerator>> page = await _moderators.GetModeratorsAsync(
                tenantId,
                new(After: cursor),
                cancellationToken
            );
            if (page.IsFailure)
                return Result.Failure<List<ModeratorDto>>(
                    page.ErrorMessage ?? "Twitch rejected the moderators read.",
                    page.ErrorCode ?? "TWITCH_ERROR",
                    errorData: page.ErrorData
                );

            moderators.AddRange(
                page.Value.Items.Select(m => new ModeratorDto(
                    m.UserId,
                    string.IsNullOrEmpty(m.UserName) ? m.UserLogin : m.UserName
                ))
            );

            cursor = page.Value.NextCursor;
        } while (!string.IsNullOrEmpty(cursor) && ++pageGuard < 100);

        return Result.Success(moderators.OrderBy(m => m.Username).ToList());
    }

    public async Task<Result> AddModeratorAsync(
        string broadcasterId,
        string targetTwitchUserId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound(broadcasterId);

        // Add Channel Moderator requires the BROADCASTER's OWN token (channel:manage:moderators is not
        // delegable to a moderator's own token the way ban/timeout/warn are) — always the tenant's stored
        // token, never the operator's, unlike most of this service's other Helix calls. A non-Twitch channel
        // goes to its own platform's moderator roster.
        string provider = await ResolveProviderAsync(tenantId, cancellationToken);
        Result added = provider switch
        {
            AuthEnums.Platform.Twitch => await _moderators.AddModeratorAsync(
                tenantId,
                targetTwitchUserId,
                cancellationToken
            ),
            _ => await _platformModerator.AddModeratorAsync(
                tenantId,
                provider,
                targetTwitchUserId,
                cancellationToken
            ),
        };
        if (added.IsFailure)
            return added;

        await PublishConfigChangedAsync(
            tenantId,
            "moderators",
            targetTwitchUserId,
            "added",
            cancellationToken
        );
        return Result.Success();
    }

    public async Task<Result> RemoveModeratorAsync(
        string broadcasterId,
        string targetTwitchUserId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound(broadcasterId);

        string provider = await ResolveProviderAsync(tenantId, cancellationToken);
        Result removed = provider switch
        {
            AuthEnums.Platform.Twitch => await _moderators.RemoveModeratorAsync(
                tenantId,
                targetTwitchUserId,
                cancellationToken
            ),
            _ => await _platformModerator.RemoveModeratorAsync(
                tenantId,
                provider,
                targetTwitchUserId,
                cancellationToken
            ),
        };
        if (removed.IsFailure)
            return removed;

        await PublishConfigChangedAsync(
            tenantId,
            "moderators",
            targetTwitchUserId,
            "removed",
            cancellationToken
        );
        return Result.Success();
    }

    // ─── Clear chat ──────────────────────────────────────────────────────────────

    public async Task<Result> ClearChatAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid tenantId))
            return Errors.ChannelNotFound(broadcasterId);

        // Clearing every message at once is a Twitch API; YouTube and Kick have none, so say so honestly.
        string provider = await ResolveProviderAsync(tenantId, cancellationToken);
        if (provider != AuthEnums.Platform.Twitch)
            return Result.Failure(
                $"Clearing all chat is a Twitch feature. {ChannelPlatformModerator.DisplayName(provider)} has no API for it.",
                "NOT_SUPPORTED"
            );

        return await _moderation.DeleteAllChatMessagesAsync(tenantId, cancellationToken);
    }

    private static Result<string> ValidateNoteContent(string? content)
    {
        string trimmed = content?.Trim() ?? "";
        if (trimmed.Length == 0)
            return Result.Failure<string>("A note can't be empty.", "VALIDATION_FAILED");
        if (trimmed.Length > NoteMaxLength)
            return Result.Failure<string>(
                $"A note can't exceed {NoteMaxLength} characters.",
                "VALIDATION_FAILED"
            );
        return Result.Success(trimmed);
    }

    // A row without a platform is never hidden: it shows for every person with its number, marked as unknown.
    private static bool MayBeAbout(
        string? storedPlatform,
        string? storedUserId,
        string platform,
        string userId
    ) =>
        (storedPlatform is null || storedPlatform == platform)
        && string.Equals(storedUserId, userId, StringComparison.OrdinalIgnoreCase);

    private static UserNoteDto ToDto(
        Record record,
        UserNoteData data,
        Dictionary<string, string> authorNames
    ) =>
        new(
            record.Id,
            data.SubjectTwitchUserId,
            data.Content,
            data.Pinned,
            authorNames.GetValueOrDefault(record.UserId),
            record.CreatedAt,
            record.UpdatedAt,
            data.SubjectPlatform
        );

    /// <summary>
    /// Reads every page of the channel's Twitch blocked-term list, short-circuiting to an honest failure on the
    /// first Helix error rather than returning a partial list. Bounded by a page guard against a pathological
    /// cursor loop.
    /// </summary>
    private async Task<Result<List<TwitchBlockedTerm>>> ReadAllBlockedTermsAsync(
        Guid operatorUserId,
        string broadcasterTwitchId,
        CancellationToken cancellationToken
    )
    {
        List<TwitchBlockedTerm> all = [];
        string? cursor = null;
        int pageGuard = 0;
        do
        {
            Result<TwitchPage<TwitchBlockedTerm>> page =
                await _moderation.GetBlockedTermsAsOperatorAsync(
                    operatorUserId,
                    broadcasterTwitchId,
                    new(After: cursor),
                    cancellationToken
                );
            if (page.IsFailure)
                return Result.Failure<List<TwitchBlockedTerm>>(
                    page.ErrorMessage ?? "Twitch rejected the blocked-terms read.",
                    page.ErrorCode ?? "TWITCH_ERROR",
                    errorData: page.ErrorData
                );

            all.AddRange(page.Value.Items);
            cursor = page.Value.NextCursor;
        } while (!string.IsNullOrEmpty(cursor) && ++pageGuard < 100);

        return Result.Success(all);
    }

    /// <summary>
    /// Resolves a set of actor ids to display names. Dashboard-originated actions store the broadcaster's
    /// internal <c>Guid</c> as the actor; EventSub-originated actions store the Twitch user id. This method
    /// handles both: UUID-shaped strings are looked up via <c>User.Id</c>; everything else via
    /// <c>User.TwitchUserId</c>. Missing ids fall back to the raw id string.
    /// </summary>
    private async Task<Dictionary<string, string>> ResolveUsernamesAsync(
        IEnumerable<string> actorIds,
        CancellationToken cancellationToken
    )
    {
        List<string> distinct =
        [
            .. actorIds
                .Where(id => !string.IsNullOrEmpty(id))
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
        if (distinct.Count == 0)
            return new(StringComparer.OrdinalIgnoreCase);

        // Split into UUID-shaped ids (stored by dashboard actions) and plain Twitch user ids.
        List<Guid> internalIds =
        [
            .. distinct.Where(id => Guid.TryParse(id, out _)).Select(Guid.Parse),
        ];
        List<string> twitchIds = [.. distinct.Where(id => !Guid.TryParse(id, out _))];

        Dictionary<string, string> result = new(StringComparer.OrdinalIgnoreCase);

        if (twitchIds.Count > 0)
        {
            Dictionary<string, string> byTwitch = await _db
                .Users.Where(u => twitchIds.Contains(u.TwitchUserId!))
                .ToDictionaryAsync(u => u.TwitchUserId!, u => u.DisplayName, cancellationToken);
            foreach (KeyValuePair<string, string> kv in byTwitch)
                result[kv.Key] = kv.Value;
        }

        if (internalIds.Count > 0)
        {
            Dictionary<string, string> byInternal = await _db
                .Users.Where(u => internalIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id.ToString(), u => u.DisplayName, cancellationToken);
            foreach (KeyValuePair<string, string> kv in byInternal)
                result[kv.Key] = kv.Value;
        }

        return result;
    }

    /// <summary>E5 dashboard live-sync: fired after every successful write so other open dashboards refetch.</summary>
    private Task PublishConfigChangedAsync(
        Guid broadcasterId,
        int ruleId,
        string action,
        CancellationToken ct
    ) =>
        PublishConfigChangedAsync(broadcasterId, "moderation-rules", ruleId.ToString(), action, ct);

    /// <summary>E5 dashboard live-sync: fired after every successful write so other open dashboards refetch.</summary>
    private Task PublishConfigChangedAsync(
        Guid broadcasterId,
        string domain,
        string? entityId,
        string action,
        CancellationToken ct
    ) =>
        _eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterId,
                Domain = domain,
                EntityId = entityId,
                Action = action,
            },
            ct
        );

    // ─── Private data shapes stored in Record.Data ───────────────────────────

    private sealed class ModerationRuleData
    {
        public string Name { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public int? DurationSeconds { get; set; }
        public string? Reason { get; set; }

        // Stored JSON can carry "settings": null; the setter folds it so readers never see null.
        [AllowNull]
        public Dictionary<string, object?> Settings
        {
            get;
            set => field = value ?? new();
        } = new();
        public List<string> ExemptRoles { get; set; } = [];
        public bool IsEnabled { get; set; } = true;
    }

    private sealed class UserNoteData
    {
        public string SubjectTwitchUserId { get; set; } = string.Empty;

        // Null on an old note whose platform is not known.
        public string? SubjectPlatform { get; set; }
        public string Content { get; set; } = string.Empty;
        public bool Pinned { get; set; }
    }

    /// <summary>The recorded shape of a <see cref="RuleAuditRecordType"/> row — one destructive rule-authoring event.</summary>
    private sealed class RuleAuditActionData
    {
        public string Action { get; set; } = string.Empty;
        public string? Subject { get; set; }
    }
}
