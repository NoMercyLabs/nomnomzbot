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

using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Middleware;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>Manages channels and their onboarding, settings, and bot lifecycle.</summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels")]
[Authorize]
[Tags("Channels")]
public class ChannelsController : BaseController
{
    private readonly IChannelService _channelService;
    private readonly IApplicationDbContext _db;
    private readonly ITwitchModeratorsApi _moderators;
    private readonly IChannelAccessService _channelAccess;
    private readonly IMembershipService _memberships;
    private readonly IUserService _users;
    private readonly IChannelDeletePreviewService _deletePreview;
    private readonly ICurrentUserService _currentUser;
    private readonly IViewAsScope _viewAs;
    private readonly IModeratorChatReaders _moderatorChat;
    private readonly ITwitchUsersApi _twitchUsers;
    private readonly ITwitchStreamsApi _twitchStreams;

    public ChannelsController(
        IChannelService channelService,
        IApplicationDbContext db,
        ITwitchModeratorsApi moderators,
        IChannelAccessService channelAccess,
        IMembershipService memberships,
        IUserService users,
        IChannelDeletePreviewService deletePreview,
        ICurrentUserService currentUser,
        IViewAsScope viewAs,
        IModeratorChatReaders moderatorChat,
        ITwitchUsersApi twitchUsers,
        ITwitchStreamsApi twitchStreams
    )
    {
        _moderatorChat = moderatorChat;
        _twitchUsers = twitchUsers;
        _twitchStreams = twitchStreams;
        _channelService = channelService;
        _db = db;
        _moderators = moderators;
        _channelAccess = channelAccess;
        _memberships = memberships;
        _users = users;
        _deletePreview = deletePreview;
        _currentUser = currentUser;
        _viewAs = viewAs;
    }

    /// <summary>
    /// List all channels the current user owns or moderates. With <c>deleted=true</c> it lists instead the
    /// channels the caller OWNS that are soft-deleted and still inside the restore window, each with its delete
    /// date and restore deadline (only an owner sees their deleted channels).
    /// </summary>
    [HttpGet]
    [AllowSuspendedTenant]
    [ProducesResponseType<PaginatedResponse<ChannelSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListChannels(
        [FromQuery] PageRequestDto request,
        CancellationToken ct,
        [FromQuery] bool deleted = false
    )
    {
        string? userId =
            User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
            ?? User.FindFirst("sub")?.Value;

        if (string.IsNullOrEmpty(userId))
            return UnauthenticatedResponse();

        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);

        if (deleted)
            return await ListDeletedChannelsAsync(userId, pagination, request, ct);

        // Fetch channels the caller moderates on Twitch so they appear even if not yet synced to the
        // ChannelModerators table. Resolve the caller's OWN channel from their identity — the key the
        // moderators sub-client turns into the caller's Twitch user id (via Channel.User.TwitchUserId) and
        // its integration token. (The old read of a `broadcaster_id` claim always returned null — the JWT
        // carries a `tenant` claim, never `broadcaster_id` — so this enrichment silently never ran.)
        IReadOnlyList<string> moderatedIds = [];
        Guid ownChannel = await _channelAccess.ResolveOwnChannelAsync(userId, ct);
        if (ownChannel != Guid.Empty)
        {
            Result<TwitchPage<TwitchModeratedChannel>> moderated =
                await _moderators.GetModeratedChannelsAsync(ownChannel, new(), ct);
            if (moderated.IsSuccess)
                moderatedIds = [.. moderated.Value.Items.Select(m => m.BroadcasterId)];
        }

        // Twitch's own role rules are the out-of-box baseline (roles-permissions §0): a caller who moderates an
        // onboarded channel gets the Moderator management role there. The per-channel onboarding sync can't grant
        // this when the CHANNEL's own token is dead, so grant it lazily here from the caller's WORKING token — the
        // moderated list above was resolved with it. Without this, a Twitch mod resolves as a role-less viewer on
        // channels they moderate and is dropped onto the participant surface with no mod tools.
        // Never under act-as: an operator viewing the list as someone must not write role rows on their behalf.
        // The role resolver computes those same rows per request instead (IActAsMembershipOverlay), so the acting
        // answers still equal the user's own login.
        if (_currentUser.Impersonation is null && Guid.TryParse(userId, out Guid callerGuid))
            await EnsureModeratorMembershipsAsync(callerGuid, moderatedIds, ct);

        Result<PagedList<ChannelSummaryDto>> result = await _channelService.GetChannelsAsync(
            userId,
            pagination,
            moderatedIds,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);

        // "View as" is a full identity swap: no channel shows a broadcaster role while a smaller role is previewed.
        if (_viewAs.CeilingLevel is not null)
            return GetPaginatedResponse(AsPreviewedRole(result.Value), request);

        return GetPaginatedResponse(result.Value, request);
    }

    // Only the owner's own soft-deleted channels, so the owner-only filter in the service is the gate and this
    // non-channel-scoped read needs no [RequireAction].
    private async Task<IActionResult> ListDeletedChannelsAsync(
        string userId,
        PaginationParams pagination,
        PageRequestDto request,
        CancellationToken ct
    )
    {
        Result<PagedList<ChannelSummaryDto>> result = await _channelService.GetDeletedChannelsAsync(
            userId,
            pagination,
            ct
        );

        return result.IsFailure switch
        {
            true => ResultResponse(result),
            false => GetPaginatedResponse(result.Value, request),
        };
    }

    public const int MaxDirectoryPageSize = 50;

    /// <summary>
    /// Search every channel this deployment serves, so any signed-in person can open its viewer chat
    /// (chat-client.md §9a "Reaching any channel"). Public fields only; live channels first. A search also
    /// lists Twitch channels off the bot (<c>onBot=false</c>, §9a "Any Twitch channel").
    /// </summary>
    [HttpGet("directory")]
    [ProducesResponseType<PaginatedResponse<PublicChannelDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SearchDirectory(
        [FromQuery] PageRequestDto request,
        [FromServices] IChannelDirectoryService directory,
        CancellationToken ct
    )
    {
        request.Take = Math.Clamp(request.Take, 1, MaxDirectoryPageSize);
        request.Page = Math.Max(request.Page, 1);
        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);

        Result<PagedList<PublicChannelDto>> result = await directory.SearchAsync(
            request.Search,
            pagination,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    // The moderator preview lists every channel in the moderated shape; the viewer preview lists them as a viewer.
    private PagedList<ChannelSummaryDto> AsPreviewedRole(PagedList<ChannelSummaryDto> page)
    {
        string role = (_viewAs.CeilingLevel == PermissionLevel.Moderator.ToLevelValue()) switch
        {
            true => "moderator",
            false => "viewer",
        };
        List<ChannelSummaryDto> items = [.. page.Items.Select(c => c with { Role = role })];
        return new PagedList<ChannelSummaryDto>(items, page.Page, page.PageSize, page.TotalCount);
    }

    // A caller who moderates a channel on Twitch (onboarded or not) should hold the Moderator management role there
    // (roles-permissions §0 — Twitch's own role rules are the baseline). Idempotently grants a TwitchBadge
    // Moderator membership only where the caller has NONE, so an existing / higher role is never downgraded.
    private async Task EnsureModeratorMembershipsAsync(
        Guid userGuid,
        IReadOnlyList<string> moderatedTwitchChannelIds,
        CancellationToken ct
    )
    {
        if (moderatedTwitchChannelIds.Count == 0)
            return;

        List<Guid> onboardedModerated = await _db
            .Channels.Where(c => moderatedTwitchChannelIds.Contains(c.TwitchChannelId))
            .Select(c => c.Id)
            .ToListAsync(ct);
        if (onboardedModerated.Count == 0)
            return;

        // IgnoreQueryFilters: onboardedModerated are channels the caller MODERATES — every one is a tenant other
        // than the request's resolved tenant (the caller's own channel). The global tenant filter would scope this
        // to the resolved tenant and thus never see those memberships, so the grant below would try to re-insert a
        // row that already exists (a hard 23505 against the partial unique index). Soft-delete is still applied by
        // the explicit DeletedAt == null.
        HashSet<Guid> alreadyMember = await _db
            .ChannelMemberships.IgnoreQueryFilters()
            .Where(m =>
                m.UserId == userGuid
                && onboardedModerated.Contains(m.BroadcasterId)
                && m.DeletedAt == null
            )
            .Select(m => m.BroadcasterId)
            .ToHashSetAsync(ct);

        foreach (Guid channelId in onboardedModerated)
        {
            if (alreadyMember.Contains(channelId))
                continue;
            // grantedByUserId null → a system sync (not a delegated grant), so the no-escalation guard is skipped.
            await _memberships.SetManagementRoleAsync(
                channelId,
                userGuid,
                ManagementRole.Moderator,
                MembershipSource.TwitchBadge,
                grantedByUserId: null,
                ct
            );
        }
    }

    /// <summary>Get all Twitch channels the current user moderates (from Twitch API, not just DB).</summary>
    [HttpGet("moderated")]
    [AllowSuspendedTenant]
    [ProducesResponseType<StatusResponseDto<List<ModeratedChannelDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetModeratedChannels(CancellationToken ct)
    {
        string? userId =
            User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
            ?? User.FindFirst("sub")?.Value;
        if (string.IsNullOrEmpty(userId))
            return UnauthenticatedResponse();

        // The caller is using the dashboard, so their readers for the channels they moderate start now, on their
        // own token. It runs in the background and at most once per five minutes.
        if (Guid.TryParse(userId, out Guid caller))
            _ = _moderatorChat.RequestSyncAsync(caller);

        // "Channels I moderate" is a property of the caller. Resolve the caller's OWN channel (the key the
        // moderators sub-client turns into the caller's Twitch user id) from their identity — the old code read
        // a `broadcaster_id` claim that is never minted (the JWT carries `tenant`), so this always 401'd. A
        // caller with no owned channel yet simply moderates nothing here.
        Guid moderatorChannelId = await _channelAccess.ResolveOwnChannelAsync(userId, ct);
        if (moderatorChannelId == Guid.Empty)
            return Ok(new StatusResponseDto<List<ModeratedChannelDto>> { Data = [] });

        Result<TwitchPage<TwitchModeratedChannel>> moderatedResult =
            await _moderators.GetModeratedChannelsAsync(moderatorChannelId, new(), ct);
        IReadOnlyList<TwitchModeratedChannel> moderated = moderatedResult.IsSuccess switch
        {
            true => moderatedResult.Value.Items,
            false => [],
        };

        // Find which ones are already onboarded in our DB. moderated ids are Twitch channel
        // string ids — match on Channel.TwitchChannelId, not the internal Guid key.
        List<string> allIds = [.. moderated.Select(m => m.BroadcasterId)];
        HashSet<string> onboardedIds = await _db
            .Channels.Where(c => allIds.Contains(c.TwitchChannelId!) && c.IsOnboarded)
            .Select(c => c.TwitchChannelId!)
            .ToHashSetAsync(ct);

        Dictionary<string, string> pictures = await TwitchPicturesAsync(allIds, ct);
        HashSet<string>? liveIds = await TwitchLiveIdsAsync(allIds, ct);

        List<ModeratedChannelDto> dtos =
        [
            .. moderated.Select(m => new ModeratedChannelDto(
                m.BroadcasterId,
                m.BroadcasterLogin,
                m.BroadcasterName,
                onboardedIds.Contains(m.BroadcasterId),
                pictures.GetValueOrDefault(m.BroadcasterId),
                liveIds?.Contains(m.BroadcasterId)
            )),
        ];

        return Ok(new StatusResponseDto<List<ModeratedChannelDto>> { Data = dtos });
    }

    // The Twitch profile picture of each channel; a channel Twitch gives no record for has none.
    private async Task<Dictionary<string, string>> TwitchPicturesAsync(
        List<string> twitchIds,
        CancellationToken ct
    )
    {
        if (twitchIds.Count == 0)
            return [];

        Result<IReadOnlyList<TwitchUser>> users = await _twitchUsers.GetUsersByIdsAsync(
            twitchIds,
            ct
        );

        return users.IsSuccess switch
        {
            true => users
                .Value.Where(user => !string.IsNullOrEmpty(user.ProfileImageUrl))
                .ToDictionary(user => user.Id, user => user.ProfileImageUrl),
            false => [],
        };
    }

    // The channels that are live now. Null when Twitch did not answer, so the list shows no live state
    // instead of a false "offline".
    private async Task<HashSet<string>?> TwitchLiveIdsAsync(
        List<string> twitchIds,
        CancellationToken ct
    )
    {
        if (twitchIds.Count == 0)
            return [];

        Result<TwitchPage<TwitchStream>> streams = await _twitchStreams.GetStreamsAsync(
            new(UserIds: twitchIds),
            new(),
            ct
        );

        return streams.IsSuccess switch
        {
            true => streams.Value.Items.Select(stream => stream.UserId).ToHashSet(),
            false => null,
        };
    }

    /// <summary>One Twitch channel the caller moderates.</summary>
    /// <param name="Id">The Twitch channel id.</param>
    /// <param name="Login">The Twitch login.</param>
    /// <param name="DisplayName">The Twitch display name.</param>
    /// <param name="IsOnboarded">True when the channel has set up this bot.</param>
    /// <param name="ProfileImageUrl">The Twitch profile picture, or null when Twitch gave none.</param>
    /// <param name="IsLive">True when the channel streams now; null when Twitch did not answer.</param>
    public record ModeratedChannelDto(
        string Id,
        string Login,
        string DisplayName,
        bool IsOnboarded,
        string? ProfileImageUrl,
        bool? IsLive
    );

    /// <summary>
    /// Enter a Twitch channel the caller moderates but the bot is NOT installed on ("Moderator mode"). Provisions
    /// a lightweight, un-onboarded tenant for the broadcaster and grants the caller the Moderator management role,
    /// so tenant resolution (Gate 1) admits them and the dashboard can switch to the channel. Gated at
    /// <c>dashboard:read</c>, but the real authorization is the live Twitch moderation check below — the caller
    /// must actually moderate <paramref name="twitchBroadcasterId"/>.
    /// </summary>
    [HttpPost("moderated/{twitchBroadcasterId}/enter")]
    [RequireAction("dashboard:read")]
    [ProducesResponseType<StatusResponseDto<ChannelSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> EnterModeratedChannel(
        string twitchBroadcasterId,
        CancellationToken ct
    )
    {
        string? userId =
            User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
            ?? User.FindFirst("sub")?.Value;
        if (string.IsNullOrEmpty(userId) || !Guid.TryParse(userId, out Guid callerGuid))
            return UnauthenticatedResponse();

        // Authorize against Twitch's own role rules: the caller must currently moderate this channel. Resolve
        // the moderated list from the caller's OWN channel + working token (the key the moderators sub-client
        // turns into the caller's Twitch user id), exactly as GetModeratedChannels does.
        Guid moderatorChannelId = await _channelAccess.ResolveOwnChannelAsync(userId, ct);
        if (moderatorChannelId == Guid.Empty)
            return UnauthorizedResponse("You do not moderate this channel.");

        Result<TwitchPage<TwitchModeratedChannel>> moderatedResult =
            await _moderators.GetModeratedChannelsAsync(moderatorChannelId, new(), ct);
        TwitchModeratedChannel? match = moderatedResult.IsSuccess switch
        {
            true => moderatedResult.Value.Items.FirstOrDefault(m =>
                m.BroadcasterId == twitchBroadcasterId
            ),
            false => null,
        };
        if (match is null)
            return UnauthorizedResponse("You do not moderate this channel.");

        string login = match.BroadcasterLogin;
        string displayName = match.BroadcasterName;

        // Get-or-create the broadcaster as a User (the owner of the tenant we provision) — a viewer/non-setup
        // identity is fine; they haven't installed the bot.
        Result<UserDto> ownerResult = await _users.GetOrCreateAsync(
            twitchBroadcasterId,
            login,
            displayName,
            cancellationToken: ct
        );
        if (ownerResult.IsFailure)
            return ResultResponse(ownerResult);
        if (!Guid.TryParse(ownerResult.Value.Id, out Guid ownerUserId))
            return InternalServerErrorResponse("Could not resolve broadcaster user id.");

        Result<Guid> tenant = await _channelService.EnsureModeratedTenantAsync(
            twitchBroadcasterId,
            login,
            displayName,
            ownerUserId,
            ct
        );
        if (tenant.IsFailure)
            return ResultResponse(tenant);

        // Gate 2 needs a role on this tenant. A caller who already holds one keeps it.
        await EnsureModeratorMembershipsAsync(callerGuid, [twitchBroadcasterId], ct);

        ChannelSummaryDto summary = new(
            tenant.Value.ToString(),
            login,
            displayName,
            null,
            false,
            "moderator",
            null,
            AuthEnums.Platform.Twitch,
            TwitchChannelId: twitchBroadcasterId
        );
        return Ok(new StatusResponseDto<ChannelSummaryDto> { Data = summary });
    }

    /// <summary>Retrieve a channel by ID — dashboard channel info, Moderator-floored like every dashboard read.</summary>
    [HttpGet("{channelId}")]
    [RequireAction("dashboard:read")]
    [ProducesResponseType<StatusResponseDto<ChannelDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetChannel(string channelId, CancellationToken ct)
    {
        Result<ChannelDto> result = await _channelService.GetAsync(channelId, ct);
        return ResultResponse(result);
    }

    /// <summary>
    /// Onboards the caller's channel. Thin by design: <see cref="IChannelService.OnboardAsync"/> owns every
    /// side effect, including publishing <c>ChannelOnboardedEvent</c> — the single onboarding path that fans
    /// out to the auto-discovered seed handlers (rewards, mods/VIPs/subs, channel info, owner profile, event
    /// responses, banned-user import, bot mod-join, default builtin commands, EventSub subscribe). The former
    /// inline Twitch-data sync that used to live here has moved into those handlers, matching every other
    /// controller's validate → service → response shape.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<StatusResponseDto<ChannelDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> OnboardChannel(
        [FromBody] CreateChannelRequest request,
        CancellationToken ct
    )
    {
        // Self-scoped: the body's BroadcasterId is the OWNER USER id, and onboarding fires the full seed
        // fan-out (EventSub subscribe, bot join, default commands…). Only the caller themselves — or a
        // platform admin — may onboard a channel; a foreign id would let any user onboard/re-onboard
        // someone else's channel.
        string? callerId =
            User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
            ?? User.FindFirst("sub")?.Value;
        if (string.IsNullOrEmpty(callerId))
            return UnauthenticatedResponse();
        if (
            !string.Equals(callerId, request.BroadcasterId, StringComparison.OrdinalIgnoreCase)
            && !User.IsInRole("admin")
        )
            return UnauthorizedResponse("You may only onboard your own channel.");

        Result<ChannelDto> result = await _channelService.OnboardAsync(
            request.BroadcasterId,
            request,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);

        return CreatedAtAction(
            nameof(GetChannel),
            new { channelId = result.Value.Id },
            new StatusResponseDto<ChannelDto>
            {
                Data = result.Value,
                Message = "Channel onboarded successfully.",
            }
        );
    }

    /// <summary>Update channel settings (language, timezone, etc.).</summary>
    [HttpPut("{channelId}")]
    [RequireAction("setup:write")]
    [ProducesResponseType<StatusResponseDto<ChannelDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateChannelSettings(
        string channelId,
        [FromBody] UpdateChannelSettingsDto request,
        CancellationToken ct
    )
    {
        Result<ChannelDto> result = await _channelService.UpdateSettingsAsync(
            channelId,
            request,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<ChannelDto> { Data = result.Value });
    }

    /// <summary>
    /// Get the channel's built-in-command personality tone. Moderator-floored like every dashboard read.
    /// </summary>
    [HttpGet("{channelId}/settings/personality")]
    [RequireAction("dashboard:read")]
    [ProducesResponseType<StatusResponseDto<ChannelPersonalityDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPersonality(string channelId, CancellationToken ct)
    {
        Result<ChannelPersonalityDto> result = await _channelService.GetPersonalityAsync(
            channelId,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>
    /// Set the channel's built-in-command personality tone (Informative, Friendly, Sassy, Hype, Chill).
    /// Broadcaster/Editor-gated like the other channel settings writes.
    /// </summary>
    [HttpPut("{channelId}/settings/personality")]
    [RequireAction("setup:write")]
    [ProducesResponseType<StatusResponseDto<ChannelPersonalityDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetPersonality(
        string channelId,
        [FromBody] SetChannelPersonalityRequest request,
        CancellationToken ct
    )
    {
        Result<ChannelPersonalityDto> result = await _channelService.SetPersonalityAsync(
            channelId,
            request.Personality,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<ChannelPersonalityDto> { Data = result.Value });
    }

    /// <summary>
    /// Get the channel's onboarding "basics" — the command prefix, default locale, auto-join, and the
    /// streamer's timezone. Moderator-floored like every dashboard read; the Settings "Bot basics" card and
    /// the onboarding basics step both prefill from this.
    /// </summary>
    [HttpGet("{channelId}/settings/basics")]
    [RequireAction("dashboard:read")]
    [ProducesResponseType<StatusResponseDto<ChannelBasicsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetBasics(string channelId, CancellationToken ct)
    {
        Result<ChannelBasicsDto> result = await _channelService.GetBasicsAsync(channelId, ct);
        return ResultResponse(result);
    }

    /// <summary>
    /// Update the channel's onboarding "basics" (command prefix, default locale, auto-join, timezone) and
    /// echo the saved values. Broadcaster/Editor-gated like the other channel settings writes; a changed
    /// prefix applies to the live chat hot path without a restart.
    /// </summary>
    [HttpPut("{channelId}/settings/basics")]
    [RequireAction("setup:write")]
    [ProducesResponseType<StatusResponseDto<ChannelBasicsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateBasics(
        string channelId,
        [FromBody] UpdateChannelSettingsDto request,
        CancellationToken ct
    )
    {
        Result<ChannelBasicsDto> result = await _channelService.UpdateBasicsAsync(
            channelId,
            request,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<ChannelBasicsDto> { Data = result.Value });
    }

    /// <summary>The channel's overlay token — every widget/overlay browser-source URL's <c>?token=</c>.</summary>
    [HttpGet("{channelId}/overlay-token")]
    [RequireAction("widget:read")]
    [ProducesResponseType<StatusResponseDto<string>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOverlayToken(string channelId, CancellationToken ct)
    {
        Result<string> result = await _channelService.GetOverlayTokenAsync(channelId, ct);
        return ResultResponse(result);
    }

    /// <summary>Mints a new overlay token — every existing widget/overlay URL for this channel stops working.</summary>
    [HttpPost("{channelId}/overlay-token/rotate")]
    [RequireAction("widget:write")]
    [ProducesResponseType<StatusResponseDto<string>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RotateOverlayToken(string channelId, CancellationToken ct)
    {
        Result<string> result = await _channelService.RotateOverlayTokenAsync(channelId, ct);
        return ResultResponse(result);
    }

    /// <summary>Bot joins the channel (subscribes to EventSub and starts listening).</summary>
    [HttpPost("{channelId}/join")]
    [RequireAction("setup:write")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> JoinChannel(string channelId, CancellationToken ct)
    {
        Result result = await _channelService.JoinAsync(channelId, ct);
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<object> { Message = "Bot joined channel." });
    }

    /// <summary>Bot leaves the channel (unsubscribes from EventSub).</summary>
    [HttpPost("{channelId}/leave")]
    [RequireAction("setup:write")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> LeaveChannel(string channelId, CancellationToken ct)
    {
        Result result = await _channelService.LeaveAsync(channelId, ct);
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<object> { Message = "Bot left channel." });
    }

    /// <summary>
    /// What deleting this channel destroys, counted from the real database, plus the consequences outside it.
    /// The delete confirm MUST render this before the destructive action can be armed.
    /// </summary>
    [HttpGet("{channelId}/delete-preview")]
    [RequireAction("setup:write")]
    [ProducesResponseType<StatusResponseDto<ChannelDeletePreviewDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PreviewDeleteChannel(string channelId, CancellationToken ct)
    {
        Result<ChannelDeletePreviewDto> result = await _deletePreview.PreviewAsync(channelId, ct);
        return ResultResponse(result);
    }

    /// <summary>
    /// Bring a soft-deleted channel back, within its restore window. Only its owner may; the answer names the
    /// accounts to connect again.
    /// </summary>
    [HttpPost("{channelId}/restore")]
    [OwnerOfDeletedTenant]
    [ProducesResponseType<StatusResponseDto<ChannelRestoredDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RestoreChannel(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid callerId))
            return UnauthenticatedResponse();

        Result<ChannelRestoredDto> result = await _channelService.RestoreAsync(
            channelId,
            callerId,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>
    /// Soft-delete a channel and everything under it. Reversible for 30 days via the restore endpoint; the
    /// blast radius the caller must be shown first comes from the delete-preview endpoint.
    /// </summary>
    [DestructiveAction(HasCountedBlastRadius = true)]
    [HttpDelete("{channelId}")]
    [RequireAction("setup:write")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteChannel(string channelId, CancellationToken ct)
    {
        Result result = await _channelService.DeleteAsync(channelId, ct);
        if (result.IsFailure)
            return ResultResponse(result);
        return NoContent();
    }

    /// <summary>
    /// What a channel reset clears, counted from the real configuration rows, grouped by settings area.
    /// A separate route from delete-preview because a reset has no restore window or external consequences,
    /// so the response shape differs; the reset confirm MUST render this before it can be armed.
    /// </summary>
    [HttpGet("{channelId}/reset-preview")]
    [RequireAction("setup:write")]
    [ProducesResponseType<StatusResponseDto<ChannelResetPreviewDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PreviewResetChannel(string channelId, CancellationToken ct)
    {
        Result<ChannelResetPreviewDto> result = await _deletePreview.PreviewResetAsync(
            channelId,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>Reset all channel bot configuration to defaults (clears Configuration entries).</summary>
    [HttpPost("{channelId}/reset")]
    [RequireAction("setup:write")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ResetChannel(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return ResultResponse(Errors.ChannelNotFound(channelId));

        // The same scope the reset-preview counts from, so the preview matches what is removed here.
        await ChannelResetScope.RemoveAsync(_db, broadcasterId, ct);

        return Ok(
            new StatusResponseDto<object> { Message = "Channel configuration reset to defaults." }
        );
    }
}
