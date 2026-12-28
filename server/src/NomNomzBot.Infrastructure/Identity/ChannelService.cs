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
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.DTOs.Billing;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Application.Platform.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Domain.Widgets.Events;
using NomNomzBot.Infrastructure.BackgroundServices;
using NomNomzBot.Infrastructure.Platform.Deployment;

namespace NomNomzBot.Infrastructure.Identity;

public class ChannelService : IChannelService
{
    private readonly IApplicationDbContext _db;
    private readonly TimeProvider _timeProvider;
    private readonly IEventBus _eventBus;
    private readonly IChannelRegistry _registry;
    private readonly ITwitchEventSubService _eventSub;
    private readonly IChatProvider _chatProvider;
    private readonly IBuiltinResponseComposer _responseComposer;
    private readonly IBotModeratorStatusService _botModeratorStatus;
    private readonly ISupportContactService _supportContact;
    private readonly IDeletedChannelAccessService _deletedAccess;
    private readonly IDeletedChannelPlanService _deletedPlans;
    private readonly DeploymentMode _deploymentMode;

    public ChannelService(
        IApplicationDbContext db,
        TimeProvider timeProvider,
        IEventBus eventBus,
        IChannelRegistry registry,
        ITwitchEventSubService eventSub,
        IChatProvider chatProvider,
        IBuiltinResponseComposer responseComposer,
        IBotModeratorStatusService botModeratorStatus,
        ISupportContactService supportContact,
        IDeletedChannelAccessService deletedAccess,
        IDeletedChannelPlanService deletedPlans,
        DeploymentContext deploymentContext
    )
    {
        _deploymentMode = deploymentContext.Mode;
        _deletedAccess = deletedAccess;
        _deletedPlans = deletedPlans;
        _supportContact = supportContact;
        _db = db;
        _timeProvider = timeProvider;
        _eventBus = eventBus;
        _registry = registry;
        _eventSub = eventSub;
        _chatProvider = chatProvider;
        _responseComposer = responseComposer;
        _botModeratorStatus = botModeratorStatus;
    }

    public async Task<Result> JoinAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcasterGuid))
            return Errors.ChannelNotFound(broadcasterId);

        Channel? channel = await _db.Channels.FirstOrDefaultAsync(
            c => c.Id == broadcasterGuid,
            cancellationToken
        );

        if (channel is null)
            return Errors.ChannelNotFound(broadcasterId);

        await SetPresenceAsync(channel, isPresent: true, cancellationToken);

        // Know on join whether the bot can moderate here, instead of after the next sweep. A failed read is
        // inconclusive and only leaves the status as it was, so it never fails the join.
        await _botModeratorStatus.ReconcileAsync(broadcasterGuid, cancellationToken);

        // Opt-in, default OFF (house rule: opt-in/default-deny) — announce the bot's own connect. Distinct
        // from the operator-configured "stream.online" event response (that fires on the STREAM going live);
        // this fires once, right here, on the real connect — never on BotLifecycleService's periodic no-op
        // reconcile of an already-joined channel, since JoinAsync only runs on an actual join.
        if (channel.AnnounceOnConnect)
        {
            string announcement = await _responseComposer.ComposeAsync(
                new()
                {
                    BroadcasterId = broadcasterGuid,
                    Personality = channel.Personality,
                    BuiltinKey = "connect",
                    Slot = "announce",
                    NeutralFallback = "I'm now active in this channel!",
                },
                cancellationToken
            );
            if (!string.IsNullOrEmpty(announcement))
                await _chatProvider.SendMessageAsync(
                    broadcasterGuid,
                    announcement,
                    cancellationToken
                );
        }

        return Result.Success();
    }

    public async Task<Result> LeaveAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcasterGuid))
            return Errors.ChannelNotFound(broadcasterId);

        Channel? channel = await _db.Channels.FirstOrDefaultAsync(
            c => c.Id == broadcasterGuid,
            cancellationToken
        );

        if (channel is null)
            return Errors.ChannelNotFound(broadcasterId);

        await SetPresenceAsync(channel, isPresent: false, cancellationToken);

        return Result.Success();
    }

    /// <summary>
    /// Brings the bot into, or takes it out of, every platform of the streamer at once: the platforms are one
    /// channel to them. Saves first, because every gate reads the saved state, then acts at once instead of on
    /// <see cref="BotLifecycleService"/>'s next tick.
    /// </summary>
    private async Task SetPresenceAsync(
        Channel channel,
        bool isPresent,
        CancellationToken cancellationToken
    )
    {
        // Past the filter: the request's tenant is one platform, and the others would stay hidden.
        List<Channel> platforms = await _db
            .Channels.IgnoreQueryFilters()
            .Where(c => c.OwnerUserId == channel.OwnerUserId && c.DeletedAt == null)
            .ToListAsync(cancellationToken);

        DateTime now = _timeProvider.GetUtcNow().UtcDateTime;
        foreach (Channel platform in platforms)
        {
            platform.Enabled = isPresent;
            if (isPresent)
                platform.BotJoinedAt = now;
        }
        await _db.SaveChangesAsync(cancellationToken);

        foreach (Channel platform in platforms)
        {
            await _registry.InvalidateSettingsAsync(platform.Id, cancellationToken);
            if (platform.Provider == AuthEnums.Platform.Twitch)
                await SetEventSubPresenceAsync(platform.Id, isPresent, cancellationToken);
            await AnnouncePresenceAsync(
                platform.Id,
                isPresent ? "joined" : "left",
                cancellationToken
            );
        }
    }

    private Task<Result> SetEventSubPresenceAsync(
        Guid channelId,
        bool isPresent,
        CancellationToken cancellationToken
    ) =>
        isPresent switch
        {
            true => _eventSub.EnsureSubscribedAsync(
                channelId,
                BotLifecycleService.ChannelEventTypes,
                cancellationToken
            ),
            false => _eventSub.UnsubscribeAllAsync(channelId, cancellationToken),
        };

    public async Task<Result<ChannelDto>> GetAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcasterGuid))
            return Errors.ChannelNotFound<ChannelDto>(broadcasterId);

        Channel? channel = await _db
            .Channels.Include(c => c.User)
            .FirstOrDefaultAsync(c => c.Id == broadcasterGuid, cancellationToken);

        if (channel is null)
            return Errors.ChannelNotFound<ChannelDto>(broadcasterId);

        return Result.Success(ToDto(channel));
    }

    public async Task<Result<IReadOnlyList<ChannelSummaryDto>>> GetAllActiveAsync(
        CancellationToken cancellationToken = default
    )
    {
        // The id becomes text after the query, for the reason SearchPublicChannelsAsync gives.
        var rows = await _db
            .Channels.Where(c => c.Enabled && c.IsOnboarded)
            .OrderBy(c => c.Name)
            .Select(c => new
            {
                c.Id,
                c.Name,
                c.User.DisplayName,
                c.User.ProfileImageUrl,
                c.IsLive,
                c.Provider,
                c.User.Color,
                c.TwitchChannelId,
            })
            .ToListAsync(cancellationToken);

        List<ChannelSummaryDto> channels =
        [
            .. rows.Select(r => new ChannelSummaryDto(
                r.Id.ToString(),
                r.Name,
                r.DisplayName,
                r.ProfileImageUrl,
                r.IsLive,
                "broadcaster",
                null,
                r.Provider,
                r.Color,
                null,
                null,
                null,
                r.TwitchChannelId
            )),
        ];

        return Result.Success<IReadOnlyList<ChannelSummaryDto>>(channels);
    }

    public async Task<Result<PagedList<ChannelSummaryDto>>> GetDeletedChannelsAsync(
        string userId,
        PaginationParams pagination,
        CancellationToken cancellationToken = default
    )
    {
        Guid.TryParse(userId, out Guid userGuid);

        // A deleted channel is hidden from every filtered read, so this is the one list that looks past the
        // filter. Only the owner sees it, and only inside the window the delete dialog promised.
        DateTime windowStart = _timeProvider
            .GetUtcNow()
            .UtcDateTime.AddDays(-ChannelDeletionPolicy.RestoreWindowDays);

        IQueryable<Channel> query = _db
            .Channels.IgnoreQueryFilters()
            .Include(c => c.User)
            .Where(c =>
                c.OwnerUserId == userGuid && c.DeletedAt != null && c.DeletedAt > windowStart
            );

        int total = await query.CountAsync(cancellationToken);

        List<Channel> rows = await query
            .OrderByDescending(c => c.DeletedAt)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(cancellationToken);
        IReadOnlyDictionary<Guid, PaidPlanEndDto> plans = await _deletedPlans.ReadAsync(
            [.. rows.Select(channel => channel.Id)],
            cancellationToken
        );

        List<ChannelSummaryDto> items =
        [
            .. rows.Select(c => new ChannelSummaryDto(
                c.Id.ToString(),
                c.Name,
                c.User.DisplayName,
                c.User.ProfileImageUrl,
                false,
                "broadcaster",
                null,
                c.Provider,
                c.User.Color,
                null,
                c.DeletedAt,
                ChannelDeletionPolicy.PermanentAfter(c.DeletedAt!.Value),
                c.TwitchChannelId,
                plans.GetValueOrDefault(c.Id)
            )),
        ];

        return Result.Success(
            new PagedList<ChannelSummaryDto>(items, pagination.Page, pagination.PageSize, total)
        );
    }

    // Tells every open dashboard of the channel that it joined, left, was deleted or was restored, so its
    // channel lists and presence refetch instead of waiting for a reload.
    private Task AnnouncePresenceAsync(Guid channelId, string action, CancellationToken ct) =>
        _eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = channelId,
                Domain = "channels",
                EntityId = channelId.ToString(),
                Action = action,
            },
            ct
        );

    public async Task<Result<PagedList<ChannelSummaryDto>>> GetChannelsAsync(
        string userId,
        PaginationParams pagination,
        IReadOnlyList<string>? additionalChannelIds = null,
        CancellationToken cancellationToken = default
    )
    {
        // userId is the internal user Guid in string form. additionalChannelIds are external Twitch
        // channel ids (from the Twitch moderation API) and resolve against Channels.TwitchChannelId.
        Guid.TryParse(userId, out Guid userGuid);

        IReadOnlyList<string> extraTwitchChannelIds = additionalChannelIds ?? [];

        // Return channels the user owns, helps in, or that are in the caller-supplied Twitch-id list.
        IReadOnlyDictionary<Guid, string> helpedRoles = await _db.HelpedChannelRolesAsync(
            userGuid,
            _timeProvider.GetUtcNow().UtcDateTime,
            cancellationToken
        );
        List<Guid> helpedChannelIds = [.. helpedRoles.Keys];
        IQueryable<Channel> query = _db
            .Channels.Include(c => c.User)
            .Where(c =>
                c.OwnerUserId == userGuid
                || helpedChannelIds.Contains(c.Id)
                || extraTwitchChannelIds.Contains(c.TwitchChannelId)
            );

        int total = await query.CountAsync(cancellationToken);

        // The caller's OWN channel(s) sort first, then alphabetical. This is load-bearing: the dashboard defaults
        // its active channel to the first item, and resolves the caller's role against it. An owner who also
        // moderates a channel whose name sorts earlier (e.g. owns "stoney_eagle" but moderates "aaoa_") would
        // otherwise default to that moderated channel and be resolved as a mere viewer there — landing on the
        // participant surface instead of their own management dashboard. Owning a channel is the strongest claim,
        // so it wins the default. Of the caller's own channels the Twitch one comes first: it holds the config.
        var rows = await query
            .OrderByDescending(c => c.OwnerUserId == userGuid)
            .ThenByDescending(c =>
                c.OwnerUserId == userGuid && c.Provider == AuthEnums.Platform.Twitch
            )
            .ThenBy(c => c.Name)
            .ThenBy(c => c.Id)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .Select(c => new
            {
                c.Id,
                // The id becomes text after the query, for the reason SearchPublicChannelsAsync gives.
                Summary = new ChannelSummaryDto(
                    string.Empty,
                    c.Name,
                    c.User.DisplayName,
                    c.User.ProfileImageUrl,
                    c.IsLive,
                    c.OwnerUserId == userGuid ? "broadcaster" : "moderator",
                    null,
                    c.Provider,
                    c.User.Color,
                    null,
                    null,
                    null,
                    c.TwitchChannelId
                ),
                c.Status,
                c.SuspendedReason,
                c.SuspendedAt,
            })
            .ToListAsync(cancellationToken);

        // A suspended channel stays in the list, carrying why and where to reach the platform, so the
        // dashboard shows the suspended view instead of failing at boot.
        string? contactUrl = rows.Any(r => IsSuspended(r.Status)) switch
        {
            true => await _supportContact.GetContactUrlAsync(cancellationToken),
            false => null,
        };
        List<ChannelSummaryDto> items =
        [
            .. rows.Select(r =>
                r.Summary with
                {
                    Id = r.Id.ToString(),
                    Role = helpedRoles.GetValueOrDefault(r.Id, r.Summary.Role),
                    Suspension = IsSuspended(r.Status) switch
                    {
                        true => new(r.Status, r.SuspendedReason, r.SuspendedAt, contactUrl),
                        false => null,
                    },
                }
            ),
        ];

        return Result.Success(
            new PagedList<ChannelSummaryDto>(items, pagination.Page, pagination.PageSize, total)
        );
    }

    private static bool IsSuspended(string status) =>
        status is AuthEnums.ChannelStatus.Suspended or AuthEnums.ChannelStatus.PlatformBanned;

    public async Task<Result<PagedList<PublicChannelDto>>> SearchPublicChannelsAsync(
        string? query,
        PaginationParams pagination,
        CancellationToken cancellationToken = default
    )
    {
        string needle = SearchNeedle(query);

        // Only an ACTIVE channel is listed: Gate 1 refuses a suspended one, so listing it would be a dead end.
        IQueryable<Channel> channels = _db.Channels.Where(c =>
            c.Status == AuthEnums.ChannelStatus.Active
        );
        if (needle.Length > 0)
            channels = NamedLike(channels, needle);

        int total = await channels.CountAsync(cancellationToken);

        // The id leaves the query as a Guid: a Guid turned to text inside SQL is upper case on SQLite and lower
        // case on Postgres, and the dashboard compares ids as text.
        var rows = await channels
            .OrderByDescending(c => c.IsLive)
            .ThenBy(c => c.NameNormalized)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .Select(c => new
            {
                c.Id,
                c.Name,
                c.User.DisplayName,
                c.User.ProfileImageUrl,
                c.IsLive,
                c.Provider,
            })
            .ToListAsync(cancellationToken);

        List<PublicChannelDto> items =
        [
            .. rows.Select(r => new PublicChannelDto(
                r.Id.ToString(),
                r.Name,
                r.DisplayName,
                r.ProfileImageUrl,
                r.IsLive,
                r.Provider
            )),
        ];

        return Result.Success(
            new PagedList<PublicChannelDto>(items, pagination.Page, pagination.PageSize, total)
        );
    }

    public async Task<Result<IReadOnlyList<ChannelChoiceDto>>> SearchChannelChoicesAsync(
        string? query,
        CancellationToken cancellationToken = default
    )
    {
        string needle = SearchNeedle(query);
        if (needle.Length == 0)
            return Result.Success<IReadOnlyList<ChannelChoiceDto>>([]);

        List<ChannelChoiceDto> choices = await NamedLike(_db.Channels, needle)
            .OrderBy(channel => channel.NameNormalized)
            .ThenBy(channel => channel.Id)
            .Take(MaxChannelChoices)
            .Select(channel => new ChannelChoiceDto(
                channel.Id,
                channel.Name,
                channel.User.DisplayName,
                channel.User.ProfileImageUrl,
                channel.Provider
            ))
            .ToListAsync(cancellationToken);

        return Result.Success<IReadOnlyList<ChannelChoiceDto>>(choices);
    }

    private const int MaxChannelChoices = 20;

    private static string SearchNeedle(string? query) =>
        query?.Trim().ToLowerInvariant() ?? string.Empty;

    private static IQueryable<Channel> NamedLike(IQueryable<Channel> channels, string needle) =>
        channels.Where(c =>
            c.NameNormalized.Contains(needle) || c.User.DisplayName.ToLower().Contains(needle)
        );

    public async Task<Result<ChannelDto>> UpdateSettingsAsync(
        string broadcasterId,
        UpdateChannelSettingsDto request,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcasterGuid))
            return Errors.ChannelNotFound<ChannelDto>(broadcasterId);

        Channel? channel = await _db
            .Channels.Include(c => c.User)
            .FirstOrDefaultAsync(c => c.Id == broadcasterGuid, cancellationToken);

        if (channel is null)
            return Errors.ChannelNotFound<ChannelDto>(broadcasterId);

        string? prefixError = ValidatePrefix(request.Prefix);
        if (prefixError is not null)
            return Result.Failure<ChannelDto>(prefixError, "VALIDATION_FAILED");

        string? botLinePrefixError = ValidateBotLinePrefix(request.BotLinePrefix);
        if (botLinePrefixError is not null)
            return Result.Failure<ChannelDto>(botLinePrefixError, "VALIDATION_FAILED");

        string? stepsError = ValidateViewerSteps(channel, request);
        if (stepsError is not null)
            return Result.Failure<ChannelDto>(stepsError, "VALIDATION_FAILED");

        await ApplyAndPersistAsync(broadcasterGuid, channel, request, cancellationToken);
        return Result.Success(ToDto(channel));
    }

    public async Task<Result<ChannelBasicsDto>> GetBasicsAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcasterGuid))
            return Errors.ChannelNotFound<ChannelBasicsDto>(broadcasterId);

        // Projection avoids loading the whole aggregate; the anonymous shape lets us map the User-owned
        // timezone alongside the channel scalars in one round trip.
        var row = await _db
            .Channels.Where(c => c.Id == broadcasterGuid)
            .Select(c => new
            {
                c.CommandPrefix,
                c.BotLinePrefix,
                c.Language,
                c.Enabled,
                c.User.Timezone,
                c.KeepActiveWhileOffline,
                c.ViewerCasualFrom,
                c.ViewerRegularFrom,
                c.ViewerVeteranFrom,
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null)
            return Errors.ChannelNotFound<ChannelBasicsDto>(broadcasterId);

        return Result.Success(
            new ChannelBasicsDto(
                row.CommandPrefix,
                row.BotLinePrefix,
                row.Language,
                row.Enabled,
                row.Timezone,
                row.KeepActiveWhileOffline,
                row.ViewerCasualFrom,
                row.ViewerRegularFrom,
                row.ViewerVeteranFrom
            )
        );
    }

    public async Task<Result<ChannelBasicsDto>> UpdateBasicsAsync(
        string broadcasterId,
        UpdateChannelSettingsDto request,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcasterGuid))
            return Errors.ChannelNotFound<ChannelBasicsDto>(broadcasterId);

        Channel? channel = await _db
            .Channels.Include(c => c.User)
            .FirstOrDefaultAsync(c => c.Id == broadcasterGuid, cancellationToken);

        if (channel is null)
            return Errors.ChannelNotFound<ChannelBasicsDto>(broadcasterId);

        string? prefixError = ValidatePrefix(request.Prefix);
        if (prefixError is not null)
            return Result.Failure<ChannelBasicsDto>(prefixError, "VALIDATION_FAILED");

        string? botLinePrefixError = ValidateBotLinePrefix(request.BotLinePrefix);
        if (botLinePrefixError is not null)
            return Result.Failure<ChannelBasicsDto>(botLinePrefixError, "VALIDATION_FAILED");

        string? stepsError = ValidateViewerSteps(channel, request);
        if (stepsError is not null)
            return Result.Failure<ChannelBasicsDto>(stepsError, "VALIDATION_FAILED");

        await ApplyAndPersistAsync(broadcasterGuid, channel, request, cancellationToken);
        return Result.Success(
            new ChannelBasicsDto(
                channel.CommandPrefix,
                channel.BotLinePrefix,
                channel.Language,
                channel.Enabled,
                channel.User.Timezone,
                channel.KeepActiveWhileOffline,
                channel.ViewerCasualFrom,
                channel.ViewerRegularFrom,
                channel.ViewerVeteranFrom
            )
        );
    }

    /// <summary>
    /// Validates the viewer activity steps as they will be stored (a value in the request, else the stored one):
    /// 1 &lt;= casual &lt; regular &lt; veteran &lt;= <see cref="ViewerActivitySteps.MaxStep"/>. Returns an error
    /// message when invalid, or null when valid.
    /// </summary>
    private static string? ValidateViewerSteps(Channel channel, UpdateChannelSettingsDto request)
    {
        if (
            request.ViewerCasualFrom is null
            && request.ViewerRegularFrom is null
            && request.ViewerVeteranFrom is null
        )
            return null;

        return ViewerActivitySteps.AreValid(
            request.ViewerCasualFrom ?? channel.ViewerCasualFrom,
            request.ViewerRegularFrom ?? channel.ViewerRegularFrom,
            request.ViewerVeteranFrom ?? channel.ViewerVeteranFrom
        ) switch
        {
            true => null,
            false =>
                $"Viewer activity steps must rise: 1 <= casual < regular < veteran <= {ViewerActivitySteps.MaxStep}.",
        };
    }

    /// <summary>
    /// Validates the command prefix: null leaves it unchanged; otherwise it must be 1-5 non-whitespace
    /// characters. Returns an error message when invalid, or null when valid/unchanged.
    /// </summary>
    private static string? ValidatePrefix(string? prefix)
    {
        if (prefix is null)
            return null;

        string trimmed = prefix.Trim();
        if (trimmed.Length is < 1 or > 5 || trimmed.Any(char.IsWhiteSpace))
            return "Command prefix must be 1-5 non-whitespace characters (e.g. \"!\").";

        return null;
    }

    /// <summary>
    /// Validates the bot-line prefix (D5): null leaves it unchanged; empty string clears it to "none";
    /// otherwise it must be 1-4 non-whitespace characters (a symbol or a single emoji, including
    /// multi-codepoint sequences). Returns an error message when invalid, or null when valid/unchanged.
    /// </summary>
    private static string? ValidateBotLinePrefix(string? prefix)
    {
        if (prefix is null || prefix.Length == 0)
            return null;

        if (prefix.Length > 4 || prefix.Any(char.IsWhiteSpace))
            return "Bot line prefix must be 1-4 non-whitespace characters (e.g. \"*\" or an emoji).";

        return null;
    }

    /// <summary>
    /// Applies the supplied (already-validated) settings to the loaded channel, persists them, refreshes the
    /// in-memory registry so the chat hot path picks up a prefix/locale change without a restart, and fans out
    /// the change for other consumers. The caller must have loaded <c>channel.User</c>.
    /// </summary>
    private async Task ApplyAndPersistAsync(
        Guid broadcasterGuid,
        Channel channel,
        UpdateChannelSettingsDto request,
        CancellationToken cancellationToken
    )
    {
        if (request.DisplayName is not null)
            channel.User.DisplayName = request.DisplayName;
        if (request.Prefix is not null)
            channel.CommandPrefix = request.Prefix.Trim();
        if (request.BotLinePrefix is not null)
            channel.BotLinePrefix =
                request.BotLinePrefix.Length == 0 ? null : request.BotLinePrefix;
        if (request.Locale is not null)
            channel.Language = request.Locale;
        if (request.Timezone is not null)
            channel.User.Timezone = request.Timezone.Length == 0 ? null : request.Timezone;
        if (request.KeepActiveWhileOffline.HasValue)
            channel.KeepActiveWhileOffline = request.KeepActiveWhileOffline.Value;
        if (request.ViewerCasualFrom.HasValue)
            channel.ViewerCasualFrom = request.ViewerCasualFrom.Value;
        if (request.ViewerRegularFrom.HasValue)
            channel.ViewerRegularFrom = request.ViewerRegularFrom.Value;
        if (request.ViewerVeteranFrom.HasValue)
            channel.ViewerVeteranFrom = request.ViewerVeteranFrom.Value;

        // The auto-join switch is a join or a leave; both save every change above and reload the registry too.
        if (request.AutoJoin is { } isPresent && isPresent != channel.Enabled)
            await SetPresenceAsync(channel, isPresent, cancellationToken);
        else
        {
            await _db.SaveChangesAsync(cancellationToken);
            await _registry.InvalidateSettingsAsync(broadcasterGuid, cancellationToken);
        }

        await _eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterGuid,
                Domain = "channel-settings",
                Action = "updated",
            },
            cancellationToken
        );
    }

    public async Task<Result<ChannelPersonalityDto>> GetPersonalityAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcasterGuid))
            return Errors.ChannelNotFound<ChannelPersonalityDto>(broadcasterId);

        // Projection avoids loading the whole aggregate for a single scalar. FirstOrDefault on a value type
        // needs the nullable projection to distinguish "no such channel" from a (never-null) tone column.
        string? personality = await _db
            .Channels.Where(c => c.Id == broadcasterGuid)
            .Select(c => c.Personality)
            .FirstOrDefaultAsync(cancellationToken);

        if (personality is null)
            return Errors.ChannelNotFound<ChannelPersonalityDto>(broadcasterId);

        return Result.Success(
            new ChannelPersonalityDto(PersonalityTone.Normalize(personality), PersonalityTone.All)
        );
    }

    public async Task<Result<ChannelPersonalityDto>> SetPersonalityAsync(
        string broadcasterId,
        string personality,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcasterGuid))
            return Errors.ChannelNotFound<ChannelPersonalityDto>(broadcasterId);

        if (!PersonalityTone.IsValid(personality))
            return Result.Failure<ChannelPersonalityDto>(
                $"Unknown personality tone '{personality}'. Valid tones: {string.Join(", ", PersonalityTone.All)}.",
                "VALIDATION_FAILED"
            );

        Channel? channel = await _db.Channels.FirstOrDefaultAsync(
            c => c.Id == broadcasterGuid,
            cancellationToken
        );
        if (channel is null)
            return Errors.ChannelNotFound<ChannelPersonalityDto>(broadcasterId);

        string normalized = PersonalityTone.Normalize(personality);
        channel.Personality = normalized;
        await _db.SaveChangesAsync(cancellationToken);

        // Refresh the in-memory registry so the live chat hot path phrases built-ins in the new tone
        // without a restart, then fan the change out for any other consumers (dashboard live push).
        await _registry.InvalidateSettingsAsync(broadcasterGuid, cancellationToken);
        await _eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterGuid,
                Domain = "channel-settings",
                EntityId = "personality",
                Action = "updated",
            },
            cancellationToken
        );

        return Result.Success(new ChannelPersonalityDto(normalized, PersonalityTone.All));
    }

    public async Task<Result<ChannelDto>> OnboardAsync(
        string broadcasterId,
        CreateChannelRequest request,
        CancellationToken cancellationToken = default
    )
    {
        // broadcasterId identifies the owning user (internal User Guid in string form). The channel's
        // own surrogate id is generated on creation; its Twitch id comes from the owner's TwitchUserId.
        if (!Guid.TryParse(broadcasterId, out Guid ownerGuid))
            return Result.Failure<ChannelDto>(
                "User not found. Cannot onboard channel.",
                "NOT_FOUND"
            );

        Channel? existing = await _db
            .Channels.Include(c => c.User)
            .FirstOrDefaultAsync(
                c =>
                    c.OwnerUserId == ownerGuid
                    && c.Provider == AuthEnums.Platform.Twitch
                    && c.DeletedAt == null,
                cancellationToken
            );

        if (existing is not null)
        {
            await ChannelOnboardingWriter.OnboardAsync(
                _db,
                existing,
                existing.User.DisplayName,
                _timeProvider.GetUtcNow().UtcDateTime,
                cancellationToken
            );
            await _db.SaveChangesAsync(cancellationToken);
            await PublishOnboardedAsync(existing, cancellationToken);
            return Result.Success(ToDto(existing));
        }

        DateTime now = _timeProvider.GetUtcNow().UtcDateTime;
        DateTime expiredBefore = ChannelDeletionPolicy.DeletedBefore(now);
        bool canRestore = await _db
            .Channels.IgnoreQueryFilters()
            .AnyAsync(
                c =>
                    c.OwnerUserId == ownerGuid
                    && c.Provider == AuthEnums.Platform.Twitch
                    && c.DeletedAt > expiredBefore,
                cancellationToken
            );
        if (canRestore)
            return Errors.ChannelDeleted<ChannelDto>();

        // Check if user exists
        User? user = await _db.Users.FirstOrDefaultAsync(u => u.Id == ownerGuid, cancellationToken);
        if (user is null)
            return Result.Failure<ChannelDto>(
                "User not found. Cannot onboard channel.",
                "NOT_FOUND"
            );

        // This makes a Twitch channel. A person with only YouTube or Kick gets theirs when they connect it.
        if (user.TwitchUserId is not { } twitchUserId)
            return Result.Failure<ChannelDto>(
                "Connect a Twitch account first.",
                "VALIDATION_FAILED"
            );

        await ExpiredChannels.ReleaseTwitchIdAsync(_db, twitchUserId, now, cancellationToken);
        Channel channel = new()
        {
            OwnerUserId = user.Id,
            TwitchChannelId = twitchUserId,
            ExternalChannelId = twitchUserId,
            Name = user.Username,
            NameNormalized = user.Username.ToLowerInvariant(),
            Enabled = true,
            DeploymentMode = await _db.ModeForNewChannelAsync(_deploymentMode, cancellationToken),
            User = user,
        };

        await _db.FollowOwnerAsync(channel, now, cancellationToken);
        _db.Channels.Add(channel);
        await ChannelOnboardingWriter.OnboardAsync(
            _db,
            channel,
            user.DisplayName,
            now,
            cancellationToken
        );
        await _db.SaveChangesAsync(cancellationToken);
        await PublishOnboardedAsync(channel, cancellationToken);

        return Result.Success(ToDto(channel));
    }

    /// <summary>
    /// Publishes <see cref="ChannelOnboardedEvent"/> so the auto-discovered onboarding seed handlers (rewards,
    /// moderator roster, memberships, subscriber/VIP standing, channel info, owner profile, event responses,
    /// banned-user import, bot mod-join, default commands, EventSub subscribe) run for this channel — the same
    /// event the Twitch-OAuth login path publishes, and the one <see cref="BackgroundServices.OnboardedChannelSeedBackfillService"/>
    /// re-fires at startup. Every handler is documented idempotent, so publishing on both a brand-new channel
    /// and a repaired (already-existing but re-onboarded) one is always safe.
    /// </summary>
    private Task PublishOnboardedAsync(Channel channel, CancellationToken cancellationToken) =>
        _eventBus.PublishAsync(NewOnboardedEvent(channel), cancellationToken);

    private static ChannelOnboardedEvent NewOnboardedEvent(Channel channel) =>
        new()
        {
            BroadcasterId = channel.Id,
            OwnerUserId = channel.OwnerUserId,
            TwitchChannelId = channel.TwitchChannelId!,
            Name = channel.Name,
        };

    public async Task<Result<Guid>> EnsureModeratedTenantAsync(
        string twitchBroadcasterId,
        string login,
        string displayName,
        Guid ownerUserId,
        CancellationToken cancellationToken = default
    )
    {
        // Cross-tenant lookup: the global tenant filter scopes reads to the request's resolved tenant (the
        // caller's own channel), so it would hide every OTHER channel — including the moderated one we're
        // provisioning. IgnoreQueryFilters lets us see it (and dodge a duplicate insert against the unique
        // TwitchChannelId index). A deleted channel is not opened: only its owner brings it back.
        Channel? existing = await _db
            .Channels.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.TwitchChannelId == twitchBroadcasterId, cancellationToken);

        if (existing?.DeletedAt is not null)
            return Errors.ChannelNotFound<Guid>(login);

        if (existing is not null)
            return Result.Success(existing.Id);

        // Deliberately NOT onboarded and NO ChannelOnboardedEvent: the bot is not installed here, so there is
        // no presence to seed. The row exists solely so Gate 1 can resolve this channel as a tenant for the
        // moderator; onboarding (and its seed fan-out) happens only if/when the broadcaster installs the bot.
        Channel channel = new()
        {
            OwnerUserId = ownerUserId,
            TwitchChannelId = twitchBroadcasterId,
            ExternalChannelId = twitchBroadcasterId,
            Name = login,
            NameNormalized = login.ToLowerInvariant(),
            DeploymentMode = await _db.ModeForNewChannelAsync(_deploymentMode, cancellationToken),
            IsOnboarded = false,
        };
        DateTime now = _timeProvider.GetUtcNow().UtcDateTime;
        await _db.FollowOwnerAsync(channel, now, cancellationToken);
        _db.Channels.Add(channel);
        await ChannelConnectionWriter.SetDisplayNameAsync(
            _db,
            channel,
            displayName,
            now,
            cancellationToken
        );
        await _db.SaveChangesAsync(cancellationToken);
        return Result.Success(channel.Id);
    }

    public async Task<Result> DeleteAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcasterGuid))
            return Errors.ChannelNotFound(broadcasterId);

        Channel? channel = await _db.Channels.FirstOrDefaultAsync(
            c => c.Id == broadcasterGuid,
            cancellationToken
        );

        if (channel is null)
            return Errors.ChannelNotFound(broadcasterId);

        // A SOFT delete. Stamping DeletedAt hides the tenant behind the global query filter — the channel and
        // everything under it disappear from every read — while the rows survive for the restore window. The
        // bot must also stop serving the channel immediately, which is what Enabled=false does; a restore
        // turns it back on. Setting DeletedAt is what makes DeletedBy get stamped by SoftDeleteInterceptor.
        channel.Enabled = false;
        channel.DeletedAt = _timeProvider.GetUtcNow().UtcDateTime;

        await _db.SaveChangesAsync(cancellationToken);
        // Deleted from here on: a caller who goes away must not leave the accounts connected or the plan running.
        await _registry.RemoveAsync(channel.Id, CancellationToken.None);
        await _deletedAccess.EndAsync(channel.Id);
        await _deletedPlans.StopAsync(channel.Id, CancellationToken.None);
        await AnnouncePresenceAsync(channel.Id, "deleted", CancellationToken.None);

        return Result.Success();
    }

    // The refusal of a deleted channel that is past its restore window; null while it can still come back.
    private Result<T>? RestoreWindowExpired<T>(Channel channel)
    {
        if (channel.DeletedAt is not DateTime deletedAt)
            return null;

        DateTime permanentAfter = ChannelDeletionPolicy.PermanentAfter(deletedAt);
        if (_timeProvider.GetUtcNow().UtcDateTime < permanentAfter)
            return null;

        return Errors.ChannelRestoreWindowExpired<T>(permanentAfter);
    }

    public async Task<Result<ChannelRestoredDto>> RestoreAsync(
        string broadcasterId,
        Guid actingUserId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcasterGuid))
            return Errors.ChannelNotFound<ChannelRestoredDto>(broadcasterId);

        // A deleted channel is invisible to every filtered read by design, so the restore path is the one
        // place that must look past the filter to find it. Only its owner finds it here.
        Channel? channel = await _db
            .Channels.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                c => c.Id == broadcasterGuid && c.OwnerUserId == actingUserId,
                cancellationToken
            );

        if (channel is null)
            return Errors.ChannelNotFound<ChannelRestoredDto>(broadcasterId);

        if (channel.DeletedAt is null)
            return Result.Success(new ChannelRestoredDto([]));

        // Past the window the promise the delete dialog made has expired; the data is being purged and a
        // half-restore would resurrect a tenant whose rows are already going away.
        Result<ChannelRestoredDto>? expired = RestoreWindowExpired<ChannelRestoredDto>(channel);
        if (expired is not null)
            return expired;

        // Read before the delete date goes: it tells a plan that ended since from one that was over long ago.
        IReadOnlyDictionary<Guid, PaidPlanEndDto> plans = await _deletedPlans.ReadAsync(
            [channel.Id],
            cancellationToken
        );
        DateTime permanentAfter = ChannelDeletionPolicy.PermanentAfter(channel.DeletedAt.Value);
        channel.DeletedAt = null;
        channel.DeletedBy = null;
        channel.Enabled = true;

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The window ended during this call, and the purge took the row first.
            return Errors.ChannelRestoreWindowExpired<ChannelRestoredDto>(permanentAfter);
        }
        IReadOnlyList<string> accounts = await _deletedAccess.TakeAccountsToReconnectAsync(
            channel.Id,
            cancellationToken
        );
        await AnnouncePresenceAsync(channel.Id, "restored", cancellationToken);
        // Subscribes the events again and refills what follows Twitch; it calls Twitch, so it runs behind the answer.
        if (channel is { IsOnboarded: true, TwitchChannelId: not null })
            _eventBus.PublishFireAndForget(NewOnboardedEvent(channel));

        return Result.Success(
            new ChannelRestoredDto(accounts, plans.GetValueOrDefault(channel.Id))
        );
    }

    public async Task<Result<string>> GetOverlayTokenAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcasterGuid))
            return Errors.ChannelNotFound<string>(broadcasterId);

        Channel? channel = await _db.Channels.FirstOrDefaultAsync(
            c => c.Id == broadcasterGuid,
            cancellationToken
        );
        if (channel is null)
            return Errors.ChannelNotFound<string>(broadcasterId);

        return Result.Success(channel.OverlayToken);
    }

    public async Task<Result<string>> RotateOverlayTokenAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcasterGuid))
            return Errors.ChannelNotFound<string>(broadcasterId);

        Channel? channel = await _db.Channels.FirstOrDefaultAsync(
            c => c.Id == broadcasterGuid,
            cancellationToken
        );
        if (channel is null)
            return Errors.ChannelNotFound<string>(broadcasterId);

        // Deleted widgets rotate too, so a restored one never brings a revoked address back.
        List<Widget> widgets = await _db
            .Widgets.IgnoreQueryFilters()
            .Where(widget => widget.BroadcasterId == broadcasterGuid)
            .ToListAsync(cancellationToken);

        channel.OverlayToken = Guid.NewGuid().ToString();
        foreach (Widget widget in widgets)
        {
            widget.OverlayToken = Widget.GenerateOverlayToken();
            widget.PreviousOverlayToken = null;
            widget.PreviousOverlayTokenExpiresAt = null;
        }
        await _db.SaveChangesAsync(cancellationToken);

        await _eventBus.PublishAsync(
            new ChannelOverlayTokenRotatedEvent { BroadcasterId = broadcasterGuid },
            cancellationToken
        );

        return Result.Success(channel.OverlayToken);
    }

    public async Task<ChannelOverlayInfo?> GetByOverlayTokenAsync(
        string token,
        CancellationToken cancellationToken = default
    )
    {
        // The id becomes text after the query, for the reason SearchPublicChannelsAsync gives.
        var channel = await _db
            .Channels.Where(c => c.OverlayToken == token)
            .Select(c => new { c.Id, c.User.DisplayName })
            .FirstOrDefaultAsync(cancellationToken);

        if (channel is null)
            return null;

        return new(channel.Id.ToString(), channel.DisplayName);
    }

    private static ChannelDto ToDto(Channel c) =>
        new(
            c.Id.ToString(),
            c.Name,
            c.User.DisplayName,
            c.User.ProfileImageUrl,
            c.IsLive,
            c.IsOnboarded,
            c.Title,
            c.GameName,
            null,
            c.Enabled ? c.BotJoinedAt : null,
            "free",
            c.Language,
            c.CreatedAt
        );
}
