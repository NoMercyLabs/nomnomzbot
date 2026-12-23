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
using System.Text.RegularExpressions;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Identifiers;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Community.Dtos;
using NomNomzBot.Application.Community.Services;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Analytics.Entities;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Identity.Entities;
using ConfigEntity = NomNomzBot.Domain.Platform.Entities.Configuration;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// Community management for a channel — viewer lists, follower/subscriber/VIP stats, trust levels, and bans.
/// Data comes live from the Twitch API (no seed/fake data); routes are scoped to <c>{channelId}</c> and require authorization.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/community")]
[Authorize]
[Tags("Community")]
public partial class CommunityController : BaseController
{
    private readonly IApplicationDbContext _db;
    private readonly ITwitchChannelsApi _channels;
    private readonly ITwitchModeratorsApi _moderators;
    private readonly ITwitchSubscriptionsApi _subscriptions;
    private const string SortByLastSeen = "last_seen";
    private const string SortByName = "name";
    private const int RegularMinMessages = 50;
    private const int RegularMinDays = 30;

    private readonly TimeProvider _timeProvider;
    private readonly ICommunityStandingService _communityStanding;
    private readonly ICurrentUserService _currentUser;
    private readonly IViewerProfileService _viewerProfile;
    private readonly ITwitchUsersApi _users;
    private readonly IUserService _userService;
    private readonly IChatEmoteCatalogue _emoteCatalogue;
    private readonly IModerationService _moderationService;

    public CommunityController(
        IApplicationDbContext db,
        ITwitchChannelsApi channels,
        ITwitchModeratorsApi moderators,
        ITwitchSubscriptionsApi subscriptions,
        TimeProvider timeProvider,
        ICommunityStandingService communityStanding,
        ICurrentUserService currentUser,
        IViewerProfileService viewerProfile,
        ITwitchUsersApi users,
        IUserService userService,
        IChatEmoteCatalogue emoteCatalogue,
        IModerationService moderationService
    )
    {
        _moderationService = moderationService;
        _emoteCatalogue = emoteCatalogue;
        _userService = userService;
        _db = db;
        _channels = channels;
        _moderators = moderators;
        _subscriptions = subscriptions;
        _timeProvider = timeProvider;
        _communityStanding = communityStanding;
        _currentUser = currentUser;
        _viewerProfile = viewerProfile;
        _users = users;
    }

    // ── Full Profile (owner punch list 2026-09-08 §3) ───────────────────────────

    /// <summary>
    /// The Community Profile page's single-person view — every per-channel-per-user data point the domain
    /// model tracks (identity/standing, moderation-history summary, chat/watch activity, economy, permits/
    /// consent, shoutout/raid/TTS overrides, command usage, free-form viewer data, and a bounded page of
    /// attributed quotes). <paramref name="userId"/> is the internal <c>User.Id</c> Guid (see
    /// <see cref="CommunityUserDto.InternalUserId"/>), not the Twitch user id the rest of this controller
    /// keys on — a Profile is opened from a Directory row that already resolved one.
    /// </summary>
    [RequireAction("community:read")]
    [HttpGet("{userId:guid}/profile")]
    [ProducesResponseType<StatusResponseDto<ViewerProfileSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetProfile(string channelId, Guid userId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<ViewerProfileSummaryDto> result = await _viewerProfile.GetProfileAsync(
            broadcasterId,
            userId,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);

        return Ok(new StatusResponseDto<ViewerProfileSummaryDto> { Data = result.Value });
    }

    /// <summary>
    /// The emotes this person's OWN Twitch channel offers (Twitch tiers/follower/bits plus 7TV, BTTV, FFZ) — the
    /// asset-inspection section of the profile. <paramref name="userId"/> is the internal <c>User.Id</c> Guid, as
    /// on the profile route. A person with no Twitch identity or no emotes gets an empty list.
    /// </summary>
    [RequireAction("community:read")]
    [HttpGet("{userId:guid}/emotes")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ChatController.ChatEmoteCatalogueDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetPersonEmotes(
        string channelId,
        Guid userId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid _))
            return BadRequestResponse("Invalid channel id.");

        Result<IReadOnlyList<ChatEmote>> emotes = await _emoteCatalogue.GetForPersonAsync(
            userId,
            ct
        );
        if (emotes.IsFailure)
            return ResultResponse(emotes);

        IReadOnlyList<ChatController.ChatEmoteCatalogueDto> data =
        [
            .. emotes.Value.Select(ChatController.ChatEmoteCatalogueDto.From),
        ];
        return Ok(
            new StatusResponseDto<IReadOnlyList<ChatController.ChatEmoteCatalogueDto>>
            {
                Data = data,
            }
        );
    }

    // ── Viewer analytics lookup ───────────────────────────────────────────────

    /// <summary>
    /// Loads the per-viewer-per-channel <see cref="ViewerProfile"/> aggregates (watch seconds, commands used)
    /// for a page of Twitch user ids, keyed by <see cref="ViewerProfile.ViewerTwitchUserId"/>. A viewer with no
    /// profile row simply has no entry — the caller keeps 0/0 (truthful: no analytics folded yet).
    /// </summary>
    private async Task<Dictionary<string, ViewerProfile>> LoadViewerProfilesAsync(
        Guid broadcasterId,
        IReadOnlyCollection<string> twitchUserIds,
        CancellationToken ct
    )
    {
        if (twitchUserIds.Count == 0)
            return [];

        return await _db
            .ViewerProfiles.AsNoTracking()
            .Where(p =>
                p.BroadcasterId == broadcasterId && twitchUserIds.Contains(p.ViewerTwitchUserId)
            )
            .ToDictionaryAsync(p => p.ViewerTwitchUserId, ct);
    }

    /// <summary>
    /// The newest moment a viewer was seen in the channel: their last chat message or the profile's LastSeenAt
    /// (follow, redemption, command, or the chatter-presence stamp), whichever is later; null when neither exists.
    /// </summary>
    private static DateTime? NewestSeen(DateTime? lastChatAt, ViewerProfile? profile)
    {
        DateTime? profileSeen = profile?.LastSeenAt;
        if (lastChatAt is null || profileSeen is null)
            return lastChatAt ?? profileSeen;

        return lastChatAt > profileSeen ? lastChatAt : profileSeen;
    }

    /// <summary>
    /// When the viewer was last seen BEFORE the current live stream began, so someone who just showed up does not
    /// read "just now". Off the air it is the newest sighting (<see cref="NewestSeen"/>). Live, the chat-presence
    /// stamp on the profile only counts when it is older than the stream; null when there is no earlier sighting.
    /// </summary>
    private async Task<DateTime?> LastSeenBeforeLiveStreamAsync(
        Guid broadcasterId,
        string twitchUserId,
        ViewerProfile? profile,
        CancellationToken ct
    )
    {
        // Evaluated in memory: a DateTimeOffset comparison does not translate on the SQLite provider.
        List<DateTimeOffset?> liveStarts = await _db
            .Streams.Where(s =>
                s.ChannelId == broadcasterId && s.StartedAt != null && s.EndedAt == null
            )
            .Select(s => s.StartedAt)
            .ToListAsync(ct);
        DateTimeOffset? liveStart = liveStarts.Max();

        DateTime? lastChat = await _db
            .ChatMessages.WrittenByPeople()
            .Where(m => m.BroadcasterId == broadcasterId && m.UserId == twitchUserId)
            .Where(m => liveStart == null || m.CreatedAt < liveStart.Value.UtcDateTime)
            .MaxAsync(m => (DateTime?)m.CreatedAt, ct);

        if (liveStart is null)
            return NewestSeen(lastChat, profile);

        DateTime? profileSeen = profile?.LastSeenAt;
        if (profileSeen is not null && profileSeen >= liveStart.Value.UtcDateTime)
            profileSeen = null;

        if (lastChat is null || profileSeen is null)
            return lastChat ?? profileSeen;

        return lastChat > profileSeen ? lastChat : profileSeen;
    }

    /// <summary>
    /// The earliest moment a viewer was observed in the channel: their first chat message or the profile's
    /// FirstSeenAt, whichever is earlier; null when the bot never observed them (never the user-record date).
    /// </summary>
    private static DateTime? EarliestSeen(DateTime? firstChatAt, ViewerProfile? profile)
    {
        DateTime? profileSeen = profile?.FirstSeenAt;
        if (firstChatAt is null || profileSeen is null)
            return firstChatAt ?? profileSeen;

        return firstChatAt < profileSeen ? firstChatAt : profileSeen;
    }

    // ── DTOs ──────────────────────────────────────────────────────────────────

    public record CommunityUserDto(
        // The Twitch user id (the moderation / trust / VIP / TTS-voice inputs all consume this).
        string Id,
        // The internal User.Id (Guid), or null when the viewer has no local User row yet. This is the id the
        // analytics viewer endpoint (GET .../analytics/viewers/{viewerUserId:guid}) is keyed on, so the client
        // can fetch a foreign viewer's engagement stats for the community detail panel.
        Guid? InternalUserId,
        string Username,
        string DisplayName,
        string? ProfileImageUrl,
        int MessageCount,
        double WatchHours,
        int CommandsUsed,
        string TrustLevel,
        bool IsBanned,
        // Real sightings only: null when the bot never observed the viewer (never the user-record date).
        DateTime? FirstSeen,
        DateTime? LastSeen,
        // The viewer's Twitch chat color, or null when never seen in chat.
        string? Color = null,
        // Subscriber rows only: true when the sub was a gift, with the gifter's display name (Twitch's own answer).
        bool Gifted = false,
        string? Gifter = null
    );

    public record UserDetailDto(
        // The Twitch user id (as the list DTOs expose it).
        string Id,
        // The internal User.Id (Guid) — the analytics viewer endpoint's key (see CommunityUserDto.InternalUserId).
        Guid? InternalUserId,
        string Username,
        string DisplayName,
        string? ProfileImageUrl,
        int MessageCount,
        double WatchHours,
        int CommandsUsed,
        string TrustLevel,
        bool IsBanned,
        DateTime? FirstSeen,
        DateTime? LastSeen,
        List<ActivityDto> RecentActivity,
        List<BanRecordDto> BanHistory,
        // Asked of Twitch for this one user: true/false when Twitch answered, null when it could not
        // (missing token or scope, or an error) — never a guess.
        bool? IsVip,
        bool? IsModerator,
        // Twitch has no artist list, so this reads the badges on the person's newest chat message here: true or
        // false from that message, null when the person has no message — never a guess.
        bool? IsArtist,
        // Asked of Twitch for this one user: subscribed or not, whether the sub was gifted and by whom; null when
        // Twitch could not answer (missing token or scope) — never a guess.
        bool? IsSubscriber = null,
        bool? Gifted = null,
        string? Gifter = null
    );

    public record ActivityDto(string Type, string Content, DateTime Timestamp);

    public record BanRecordDto(
        string Id,
        string BannedBy,
        string? Reason,
        DateTime BannedAt,
        DateTime? UnbannedAt
    );

    public record CommunityStatsDto(int Followers, int Subscribers, int Vips, int Moderators);

    /// <summary>
    /// Minimal option projection for the "pick a viewer" autocomplete inputs. <c>Id</c> is the Twitch user id
    /// (the identifier the moderation / trust / VIP / TTS-voice inputs all consume — never the internal
    /// <c>User.Id</c> Guid); <c>Label</c> is the display name, <c>SubLabel</c> the username.
    /// </summary>
    /// <remarks>
    /// <c>ImageUrl</c> is the stored Twitch profile picture (null when the bot has none). <c>InChannel</c> is
    /// true when the person chatted here or has a tracked <see cref="ViewerProfile"/> here. Public Twitch
    /// identity only — nothing from another channel.
    /// </remarks>
    public record ViewerOptionDto(
        string Id,
        string Label,
        string SubLabel,
        string? ImageUrl,
        bool InChannel
    );

    /// <summary>
    /// A Twitch account resolved straight from the platform by login (Helix Get Users) — for a person the bot
    /// has never seen, so a streamer can ban or time them out ahead of time. <c>Id</c> is the Twitch user id
    /// the moderation writes consume.
    /// </summary>
    public record PlatformViewerDto(
        string Id,
        string Login,
        string DisplayName,
        string? ProfileImageUrl,
        DateTimeOffset CreatedAt
    );

    public record CommunityBannedUserDto(
        string Id,
        string Username,
        string DisplayName,
        string? ProfileImageUrl,
        string Reason,
        string BannedBy,
        DateTime BannedAt
    );

    public record SetTrustLevelRequest(string Level);

    public record BanRequest(string Reason);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private record BanEntry(
        string UserId,
        string Username,
        string DisplayName,
        string? ProfileImageUrl,
        string Reason,
        string BannedBy,
        DateTime BannedAt
    );

    // ── Viewer autocomplete ──────────────────────────────────────────────────

    /// <summary>
    /// Autocomplete search over the channel's known viewers — the users who have chatted in this channel or
    /// carry a tracked <see cref="ViewerProfile"/> — by username or display name. Powers the "pick a viewer"
    /// inputs that feed moderation, trust, VIP, and TTS-voice assignment; each option's id is the Twitch user
    /// id those flows consume. An empty query returns the first page of viewers ordered by display name.
    /// <c>scope=all</c> searches every user the bot knows, in any channel; each option says whether the
    /// person is known in this channel.
    /// </summary>
    [RequireAction("community:read")]
    [HttpGet("search")]
    [ProducesResponseType<StatusResponseDto<List<ViewerOptionDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SearchViewers(
        string channelId,
        [FromQuery] string? q,
        [FromQuery] int? limit,
        [FromQuery] string? scope,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        string reach = string.IsNullOrWhiteSpace(scope) switch
        {
            true => "channel",
            false => scope.Trim().ToLowerInvariant(),
        };
        if (reach is not ("channel" or "all"))
            return BadRequestResponse("Scope is channel or all.", "INVALID_SCOPE");

        int take = Math.Clamp(limit ?? 20, 1, 50);
        string term = (q ?? string.Empty).Trim().ToLowerInvariant();

        // A "channel viewer" is a User who has chatted here or has a tracked ViewerProfile here — both keyed
        // on the Twitch user id (ChatMessage.UserId / ViewerProfile.ViewerTwitchUserId == User.TwitchUserId).
        IQueryable<User> known = _db.Users.Where(u => u.TwitchUserId != null);
        IQueryable<ChatMessage> peopleLines = _db.ChatMessages.WrittenByPeople();
        IQueryable<User> viewers = (reach == "all") switch
        {
            true => known,
            false => known.Where(u =>
                peopleLines.Any(m => m.BroadcasterId == broadcasterId && m.UserId == u.TwitchUserId)
                || _db.ViewerProfiles.Any(p =>
                    p.BroadcasterId == broadcasterId && p.ViewerTwitchUserId == u.TwitchUserId
                )
            ),
        };

        if (term.Length > 0)
            viewers = viewers.Where(u =>
                u.UsernameNormalized.Contains(term) || u.DisplayName.ToLower().Contains(term)
            );

        List<ViewerOptionDto> options = await viewers
            .OrderBy(u => u.DisplayName)
            .Take(take)
            .Select(u => new ViewerOptionDto(
                u.TwitchUserId!,
                u.DisplayName,
                u.Username,
                u.ProfileImageUrl,
                peopleLines.Any(m => m.BroadcasterId == broadcasterId && m.UserId == u.TwitchUserId)
                    || _db.ViewerProfiles.Any(p =>
                        p.BroadcasterId == broadcasterId && p.ViewerTwitchUserId == u.TwitchUserId
                    )
            ))
            .ToListAsync(ct);

        return Ok(new StatusResponseDto<List<ViewerOptionDto>> { Data = options });
    }

    /// <summary>
    /// Looks a typed login up on Twitch itself (Helix Get Users by login, app token) so a viewer the bot has
    /// never seen can still be picked for a ban or timeout. A leading <c>@</c> and letter case are ignored.
    /// 404 <c>TWITCH_USER_NOT_FOUND</c> when no such account exists; a Twitch outage is reported as the
    /// upstream failure, never as "not found".
    /// </summary>
    [RequireAction("community:read")]
    [HttpGet("lookup")]
    [ProducesResponseType<StatusResponseDto<PlatformViewerDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> LookupPlatformViewer(
        string channelId,
        [FromQuery] string? login,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid _))
            return BadRequestResponse("Invalid channel id.");

        string normalised = (login ?? string.Empty).Trim().TrimStart('@').ToLowerInvariant();
        if (!TwitchLoginPattern().IsMatch(normalised))
            return BadRequestResponse("Enter a valid Twitch login.", "INVALID_TWITCH_LOGIN");

        Result<IReadOnlyList<TwitchUser>> found = await _users.GetUsersByLoginsAsync(
            [normalised],
            ct
        );
        if (found.IsFailure)
            return ResultResponse(found);

        TwitchUser? user = found.Value.FirstOrDefault(u =>
            string.Equals(u.Login, normalised, StringComparison.OrdinalIgnoreCase)
        );
        if (user is null)
            return NotFoundResponse(
                $"No Twitch account named {normalised}.",
                "TWITCH_USER_NOT_FOUND"
            );

        // Save the account through the same get-or-create path chat uses, so the person is "known" from now on.
        string? imageUrl = string.IsNullOrWhiteSpace(user.ProfileImageUrl) switch
        {
            true => null,
            false => user.ProfileImageUrl,
        };
        Result<UserDto> saved = await _userService.UpsertTwitchProfileAsync(
            user.Id,
            user.Login,
            user.DisplayName,
            imageUrl,
            ct
        );
        if (saved.IsFailure)
            return ResultResponse(saved);

        return Ok(
            new StatusResponseDto<PlatformViewerDto>
            {
                Data = new PlatformViewerDto(
                    user.Id,
                    user.Login,
                    user.DisplayName,
                    string.IsNullOrWhiteSpace(user.ProfileImageUrl) ? null : user.ProfileImageUrl,
                    user.CreatedAt
                ),
            }
        );
    }

    [GeneratedRegex("^[a-z0-9_]{1,25}$")]
    private static partial Regex TwitchLoginPattern();

    // ── Paginated user list ──────────────────────────────────────────────────

    /// <summary>List community members for a channel, filterable by role (follower, VIP, moderator, or all chatters) and paginated.</summary>
    [RequireAction("community:read")]
    [HttpGet]
    [ProducesResponseType<PaginatedResponse<CommunityUserDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListMembers(
        string channelId,
        [FromQuery] PageRequestDto request,
        [FromQuery] string? role,
        [FromQuery] string? cursor,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        // sort: last_seen (default, newest first) or name (A to Z); order flips it. It orders the lists this
        // server holds (all, moderator, regular); the Twitch-paged roles keep Twitch's own order.
        bool sortByName = string.Equals(
            request.Sort,
            SortByName,
            StringComparison.OrdinalIgnoreCase
        );
        if (
            !string.IsNullOrWhiteSpace(request.Sort)
            && !sortByName
            && !string.Equals(request.Sort, SortByLastSeen, StringComparison.OrdinalIgnoreCase)
        )
            return BadRequestResponse(
                $"Unknown sort '{request.Sort}'. Use {SortByLastSeen} or {SortByName}."
            );

        // Subscribers tab: cursor-based pagination from Twitch, like the follower tab. A gifted sub carries the
        // gifter Twitch reports.
        if (string.Equals(role, "subscriber", StringComparison.OrdinalIgnoreCase))
        {
            Result<TwitchPage<TwitchBroadcasterSubscription>> subPage =
                await _subscriptions.GetBroadcasterSubscriptionsAsync(
                    broadcasterId,
                    null,
                    new(After: cursor, PageSize: request.Take),
                    ct
                );
            IReadOnlyList<TwitchBroadcasterSubscription> subs = subPage.IsSuccess switch
            {
                true => subPage.Value.Items,
                false => [],
            };
            string? subNextCursor = subPage.IsSuccess ? subPage.Value.NextCursor : null;
            List<string> subIds = [.. subs.Select(s => s.UserId)];

            Dictionary<string, User> subUsers = await _db
                .Users.Where(u => subIds.Contains(u.TwitchUserId!))
                .ToDictionaryAsync(u => u.TwitchUserId!, ct);
            Dictionary<string, ViewerProfile> subProfiles = await LoadViewerProfilesAsync(
                broadcasterId,
                subIds,
                ct
            );
            var subChatStats = await _db
                .ChatMessages.WrittenByPeople()
                .Where(m => m.BroadcasterId == broadcasterId && subIds.Contains(m.UserId))
                .GroupBy(m => m.UserId)
                .Select(g => new
                {
                    UserId = g.Key,
                    MessageCount = g.Count(),
                    FirstSeen = g.Min(m => m.CreatedAt),
                    LastSeen = g.Max(m => m.CreatedAt),
                })
                .ToDictionaryAsync(c => c.UserId, ct);

            List<CommunityUserDto> subItems =
            [
                .. subs.Select(s =>
                {
                    subUsers.TryGetValue(s.UserId, out User? user);
                    subChatStats.TryGetValue(s.UserId, out var stats);
                    subProfiles.TryGetValue(s.UserId, out ViewerProfile? profile);
                    return new CommunityUserDto(
                        s.UserId,
                        user?.Id,
                        user?.Username ?? s.UserLogin,
                        user?.DisplayName ?? s.UserName,
                        user?.ProfileImageUrl,
                        stats?.MessageCount ?? 0,
                        profile is null ? 0 : profile.TotalWatchSeconds / 3600.0,
                        profile is null ? 0 : (int)profile.TotalCommandsUsed,
                        "subscriber",
                        false,
                        EarliestSeen(stats?.FirstSeen, profile),
                        NewestSeen(stats?.LastSeen, profile),
                        user?.Color,
                        s.IsGift,
                        s.IsGift ? s.GifterName : null
                    );
                }),
            ];

            return Ok(
                new PaginatedResponse<CommunityUserDto>
                {
                    Data = subItems,
                    HasMore = subNextCursor is not null,
                    NextPage = subNextCursor is not null ? request.Page + 1 : null,
                    NextCursor = subNextCursor,
                    Total = subPage.IsSuccess ? subPage.Value.Total : 0,
                }
            );
        }

        // Followers tab: cursor-based pagination directly from Twitch (the sub-client resolves the tenant
        // Guid → Twitch id internally; a missing token / scope degrades to an empty page).
        if (string.Equals(role, "follower", StringComparison.OrdinalIgnoreCase))
        {
            Result<TwitchPage<TwitchChannelFollower>> followerPage =
                await _channels.GetChannelFollowersAsync(
                    broadcasterId,
                    new(After: cursor, PageSize: request.Take),
                    ct
                );
            IReadOnlyList<TwitchChannelFollower> followers = followerPage.IsSuccess switch
            {
                true => followerPage.Value.Items,
                false => [],
            };
            string? nextCursor = followerPage.IsSuccess ? followerPage.Value.NextCursor : null;
            int total = followerPage.IsSuccess ? followerPage.Value.Total : 0;

            // Follower ids are Twitch user string ids — join on User.TwitchUserId.
            List<string> followerIds = [.. followers.Select(f => f.UserId)];

            Dictionary<string, User> users = await _db
                .Users.Where(u => followerIds.Contains(u.TwitchUserId!))
                .ToDictionaryAsync(u => u.TwitchUserId!, ct);

            var chatStats = await _db
                .ChatMessages.WrittenByPeople()
                .Where(m => m.BroadcasterId == broadcasterId && followerIds.Contains(m.UserId))
                .GroupBy(m => m.UserId)
                .Select(g => new
                {
                    UserId = g.Key,
                    MessageCount = g.Count(),
                    FirstSeen = g.Min(m => m.CreatedAt),
                    LastSeen = g.Max(m => m.CreatedAt),
                })
                .ToDictionaryAsync(c => c.UserId, ct);

            Dictionary<string, ViewerProfile> followerProfiles = await LoadViewerProfilesAsync(
                broadcasterId,
                followerIds,
                ct
            );

            List<CommunityUserDto> followerItems =
            [
                .. followers.Select(f =>
                {
                    users.TryGetValue(f.UserId, out User? user);
                    chatStats.TryGetValue(f.UserId, out var stats);
                    followerProfiles.TryGetValue(f.UserId, out ViewerProfile? profile);

                    return new CommunityUserDto(
                        f.UserId,
                        user?.Id,
                        user?.Username ?? f.UserLogin,
                        user?.DisplayName ?? f.UserName,
                        user?.ProfileImageUrl,
                        stats?.MessageCount ?? 0,
                        profile is null ? 0 : profile.TotalWatchSeconds / 3600.0,
                        profile is null ? 0 : (int)profile.TotalCommandsUsed,
                        "viewer",
                        false,
                        EarliestSeen(stats?.FirstSeen, profile),
                        NewestSeen(stats?.LastSeen, profile),
                        user?.Color
                    );
                }),
            ];

            return Ok(
                new PaginatedResponse<CommunityUserDto>
                {
                    Data = followerItems,
                    HasMore = nextCursor is not null,
                    NextCursor = nextCursor,
                    Total = total,
                }
            );
        }

        int skip = (request.Page - 1) * request.Take;

        // VIP tab: cursor-based pagination directly from Twitch, like the follower tab.
        if (string.Equals(role, "vip", StringComparison.OrdinalIgnoreCase))
        {
            // Twitch pages by cursor only. A client that sends a page number instead of the cursor gets the
            // cursor found by walking the pages before it; an explicit cursor always wins.
            (string? vipAfter, bool pastTheEnd) = await ResolveVipCursorAsync(
                broadcasterId,
                request,
                cursor,
                ct
            );
            Result<TwitchPage<TwitchVip>> vipPage = pastTheEnd switch
            {
                true => Result.Success(new TwitchPage<TwitchVip>([], null, 0)),
                false => await _moderators.GetVipsAsync(
                    broadcasterId,
                    new(After: vipAfter, PageSize: request.Take),
                    ct
                ),
            };
            IReadOnlyList<TwitchVip> pagedVips = vipPage.IsSuccess ? vipPage.Value.Items : [];
            string? vipNextCursor = vipPage.IsSuccess ? vipPage.Value.NextCursor : null;
            int vipTotal = await CountVipsAsync(broadcasterId, ct);

            // VIP ids are Twitch user string ids — join on User.TwitchUserId.
            List<string> vipIds = [.. pagedVips.Select(v => v.UserId)];

            Dictionary<string, User> vipUsers = await _db
                .Users.Where(u => vipIds.Contains(u.TwitchUserId!))
                .ToDictionaryAsync(u => u.TwitchUserId!, ct);

            var vipChatStats = await _db
                .ChatMessages.WrittenByPeople()
                .Where(m => m.BroadcasterId == broadcasterId && vipIds.Contains(m.UserId))
                .GroupBy(m => m.UserId)
                .Select(g => new
                {
                    UserId = g.Key,
                    MessageCount = g.Count(),
                    FirstSeen = g.Min(m => m.CreatedAt),
                    LastSeen = g.Max(m => m.CreatedAt),
                })
                .ToDictionaryAsync(c => c.UserId, ct);

            Dictionary<string, ViewerProfile> vipProfiles = await LoadViewerProfilesAsync(
                broadcasterId,
                vipIds,
                ct
            );

            List<CommunityUserDto> vipItems =
            [
                .. pagedVips.Select(v =>
                {
                    vipUsers.TryGetValue(v.UserId, out User? user);
                    vipChatStats.TryGetValue(v.UserId, out var stats);
                    vipProfiles.TryGetValue(v.UserId, out ViewerProfile? profile);
                    return new CommunityUserDto(
                        v.UserId,
                        user?.Id,
                        user?.Username ?? v.UserLogin,
                        user?.DisplayName ?? v.UserName,
                        user?.ProfileImageUrl,
                        stats?.MessageCount ?? 0,
                        profile is null ? 0 : profile.TotalWatchSeconds / 3600.0,
                        profile is null ? 0 : (int)profile.TotalCommandsUsed,
                        "vip",
                        false,
                        EarliestSeen(stats?.FirstSeen, profile),
                        NewestSeen(stats?.LastSeen, profile),
                        user?.Color
                    );
                }),
            ];

            return Ok(
                new PaginatedResponse<CommunityUserDto>
                {
                    Data = vipItems,
                    HasMore = vipNextCursor is not null,
                    NextPage = vipNextCursor is not null ? request.Page + 1 : null,
                    NextCursor = vipNextCursor,
                    Total = vipTotal,
                }
            );
        }

        // Candidate ids live in Twitch-user-id space (ChatMessage.UserId is the Twitch id; moderator
        // ids are projected from the moderator's User.TwitchUserId).
        List<string> candidateUserIds;

        if (string.Equals(role, "moderator", StringComparison.OrdinalIgnoreCase))
        {
            candidateUserIds = await _db
                .ChannelModerators.Where(cm => cm.ChannelId == broadcasterId)
                .Select(cm => cm.User.TwitchUserId!)
                .ToListAsync(ct);
        }
        else if (string.Equals(role, "regular", StringComparison.OrdinalIgnoreCase))
        {
            // A regular has been around and keeps talking: enough messages, first seen long enough ago (the
            // same 50 messages / 30 days the Regular trust tier asks for). Real ViewerProfile aggregates only.
            DateTime firstSeenBefore = _timeProvider
                .GetUtcNow()
                .UtcDateTime.AddDays(-RegularMinDays);
            candidateUserIds = await _db
                .ViewerProfiles.Where(p =>
                    p.BroadcasterId == broadcasterId
                    && p.TotalMessages >= RegularMinMessages
                    && p.FirstSeenAt != null
                    && p.FirstSeenAt <= firstSeenBefore
                )
                .Select(p => p.ViewerTwitchUserId)
                .ToListAsync(ct);
        }
        else
        {
            // No role filter (all users): chatters + mods
            List<string> chattedIds = await _db
                .ChatMessages.WrittenByPeople()
                .Where(m => m.BroadcasterId == broadcasterId)
                .Select(m => m.UserId)
                .Distinct()
                .ToListAsync(ct);

            List<string> modIds = await _db
                .ChannelModerators.Where(cm => cm.ChannelId == broadcasterId)
                .Select(cm => cm.User.TwitchUserId!)
                .ToListAsync(ct);

            // A viewer seen only by presence (in chat, never spoke) holds a stamped ViewerProfile.LastSeenAt.
            List<string> presentIds = await _db
                .ViewerProfiles.Where(p => p.BroadcasterId == broadcasterId && p.LastSeenAt != null)
                .Select(p => p.ViewerTwitchUserId)
                .ToListAsync(ct);

            candidateUserIds = [.. chattedIds.Union(modIds).Union(presentIds).Distinct()];
        }

        int totalCount = candidateUserIds.Count;
        bool isRegularList = string.Equals(role, "regular", StringComparison.OrdinalIgnoreCase);

        // Chat stats for message counts / first/last seen
        var chatStats2 = await _db
            .ChatMessages.WrittenByPeople()
            .Where(m => m.BroadcasterId == broadcasterId && candidateUserIds.Contains(m.UserId))
            .GroupBy(m => m.UserId)
            .Select(g => new
            {
                UserId = g.Key,
                MessageCount = g.Count(),
                FirstSeen = g.Min(m => m.CreatedAt),
                LastSeen = g.Max(m => m.CreatedAt),
            })
            .ToDictionaryAsync(c => c.UserId, ct);

        Dictionary<string, ViewerProfile> viewerProfiles = await LoadViewerProfilesAsync(
            broadcasterId,
            candidateUserIds,
            ct
        );

        // Default: the most recently seen first. sort=name: A to Z by display name. The never seen and the
        // nameless come last in both directions, and both sorts end in a stable id order.
        bool descending = PaginationParams.IsDescending(request.Order, natural: !sortByName);
        Dictionary<string, string> sortNames = sortByName switch
        {
            true => await _db
                .Users.Where(u => candidateUserIds.Contains(u.TwitchUserId!))
                .ToDictionaryAsync(
                    u => u.TwitchUserId!,
                    u => string.IsNullOrEmpty(u.DisplayName) ? u.Username : u.DisplayName,
                    ct
                ),
            false => [],
        };
        DateTime? SeenAt(string id) =>
            NewestSeen(
                chatStats2.TryGetValue(id, out var stats) ? stats.LastSeen : null,
                viewerProfiles.GetValueOrDefault(id)
            );
        string? NameOf(string id) => sortNames.GetValueOrDefault(id);

        IOrderedEnumerable<string> known = candidateUserIds.OrderBy(id =>
            sortByName ? NameOf(id) is null : SeenAt(id) is null
        );
        IOrderedEnumerable<string> ordered = (sortByName, descending) switch
        {
            (true, false) => known.ThenBy(NameOf, StringComparer.OrdinalIgnoreCase),
            (true, true) => known.ThenByDescending(NameOf, StringComparer.OrdinalIgnoreCase),
            (false, false) => known.ThenBy(SeenAt),
            (false, true) => known.ThenByDescending(SeenAt),
        };
        List<string> pagedIds =
        [
            .. ordered.ThenBy(id => id, StringComparer.Ordinal).Skip(skip).Take(request.Take + 1),
        ];

        Dictionary<string, User> users2 = await _db
            .Users.Where(u => pagedIds.Contains(u.TwitchUserId!))
            .ToDictionaryAsync(u => u.TwitchUserId!, ct);

        HashSet<string> moderatorIds = await _db
            .ChannelModerators.Where(cm =>
                cm.ChannelId == broadcasterId && pagedIds.Contains(cm.User.TwitchUserId!)
            )
            .Select(cm => cm.User.TwitchUserId!)
            .ToHashSetAsync(ct);

        Dictionary<string, string> trustConfigs = await _db
            .Configurations.Where(c =>
                c.BroadcasterId == broadcasterId && c.Key.StartsWith("trust:")
            )
            .ToDictionaryAsync(c => c.Key, c => c.Value ?? "viewer", ct);

        HashSet<string> bannedIds = await _db
            .Configurations.Where(c => c.BroadcasterId == broadcasterId && c.Key.StartsWith("ban:"))
            .Select(c => c.Key.Substring(4))
            .ToHashSetAsync(ct);

        List<CommunityUserDto> items =
        [
            .. pagedIds
                .Take(request.Take)
                .Select(userId =>
                {
                    users2.TryGetValue(userId, out User? user);
                    chatStats2.TryGetValue(userId, out var stats);
                    viewerProfiles.TryGetValue(userId, out ViewerProfile? profile);

                    string trustLevel =
                        trustConfigs.TryGetValue($"trust:{userId}", out string? t) ? t
                        : moderatorIds.Contains(userId) ? "moderator"
                        : isRegularList ? "regular"
                        : "viewer";

                    bool isBanned = bannedIds.Contains(userId);

                    return new CommunityUserDto(
                        userId,
                        user?.Id,
                        user?.Username ?? "",
                        user?.DisplayName ?? "",
                        user?.ProfileImageUrl,
                        stats?.MessageCount ?? 0,
                        profile is null ? 0 : profile.TotalWatchSeconds / 3600.0,
                        profile is null ? 0 : (int)profile.TotalCommandsUsed,
                        trustLevel,
                        isBanned,
                        EarliestSeen(stats?.FirstSeen, profile),
                        NewestSeen(stats?.LastSeen, profile),
                        user?.Color
                    );
                }),
        ];

        bool hasMore = pagedIds.Count > request.Take;

        return Ok(
            new PaginatedResponse<CommunityUserDto>
            {
                Data = items,
                NextPage = hasMore ? request.Page + 1 : null,
                HasMore = hasMore,
                Total = totalCount,
            }
        );
    }

    // ── Community stats ──────────────────────────────────────────────────────

    /// <summary>Get follower, subscriber, VIP, and moderator counts for a channel, sourced live from Twitch where available.</summary>
    [RequireAction("community:read")]
    [HttpGet("stats")]
    [ProducesResponseType<StatusResponseDto<CommunityStatsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStats(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        // Followers, subscribers, and VIP count from Twitch (authoritative). Each sub-client resolves the
        // tenant Guid internally and returns a Result; a failure (no token / missing scope) leaves the value
        // at 0 — surfaced for the user through the scope-diagnostics endpoint rather than thrown here.
        Result<int> followerResult = await _channels.GetChannelFollowerCountAsync(
            broadcasterId,
            ct
        );
        int followers = followerResult.IsSuccess ? followerResult.Value : 0;

        Result<int> subscriberResult = await _subscriptions.GetSubscriberCountAsync(
            broadcasterId,
            ct
        );
        int subscribers = subscriberResult.IsSuccess ? subscriberResult.Value : 0;

        int vipCount = await CountVipsAsync(broadcasterId, ct);

        // Moderators: use the DB as the primary source because the community list
        // already reads from this table and it reflects onboarding sync.
        int moderatorCount = await _db.ChannelModerators.CountAsync(
            cm => cm.ChannelId == broadcasterId,
            ct
        );

        return Ok(
            new StatusResponseDto<CommunityStatsDto>
            {
                Data = new(followers, subscribers, vipCount, moderatorCount),
            }
        );
    }

    /// <summary>
    /// The Twitch cursor that starts the requested VIP page. The request cursor wins; with none, page 1
    /// starts at the beginning and page N walks N-1 pages. A walk that runs out of pages, or fails, means
    /// the page is past the end.
    /// </summary>
    private async Task<(string? After, bool PastTheEnd)> ResolveVipCursorAsync(
        Guid broadcasterId,
        PageRequestDto request,
        string? cursor,
        CancellationToken ct
    )
    {
        if (cursor is not null || request.Page <= 1)
            return (cursor, false);

        string? after = null;
        for (int skipped = 1; skipped < request.Page; skipped++)
        {
            Result<TwitchPage<TwitchVip>> page = await _moderators.GetVipsAsync(
                broadcasterId,
                new(After: after, PageSize: request.Take),
                ct
            );
            if (page.IsFailure || page.Value.NextCursor is null)
                return (null, true);

            after = page.Value.NextCursor;
        }

        return (after, false);
    }

    /// <summary>
    /// Twitch Get VIPs reports no total, so the count walks every page (max 100 per page) until the cursor
    /// runs out. A failed page yields 0 — never a partial count.
    /// </summary>
    private async Task<int> CountVipsAsync(Guid broadcasterId, CancellationToken ct)
    {
        int count = 0;
        string? cursor = null;
        do
        {
            Result<TwitchPage<TwitchVip>> page = await _moderators.GetVipsAsync(
                broadcasterId,
                new(After: cursor, PageSize: 100),
                ct
            );
            if (page.IsFailure)
                return 0;

            count += page.Value.Items.Count;
            cursor = page.Value.NextCursor;
        } while (cursor is not null);

        return count;
    }

    // ── Banned users list ────────────────────────────────────────────────────

    /// <summary>List banned users for a channel, paginated, with ban reason and moderator identity.</summary>
    [RequireAction("community:read")]
    [HttpGet("bans")]
    [ProducesResponseType<PaginatedResponse<CommunityBannedUserDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetBans(
        string channelId,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        int skip = (request.Page - 1) * request.Take;

        Guid? broadcasterId = Guid.TryParse(channelId, out Guid g) ? g : null;

        List<ConfigEntity> banConfigs = await _db
            .Configurations.Where(c => c.BroadcasterId == broadcasterId && c.Key.StartsWith("ban:"))
            .OrderByDescending(c => c.CreatedAt)
            .Skip(skip)
            .Take(request.Take + 1)
            .ToListAsync(ct);

        // Collect any UUIDs stored as BannedBy (legacy records written before the display-name fix).
        List<BanEntry?> entries =
        [
            .. banConfigs
                .Take(request.Take)
                .Select(c =>
                    (c.Value is not null) switch
                    {
                        true => JsonSerializer.Deserialize<BanEntry>(c.Value, JsonOptions),
                        false => null,
                    }
                ),
        ];

        HashSet<Guid> legacyModGuids =
        [
            .. entries
                .Where(e => e is not null && Guid.TryParse(e.BannedBy, out _))
                .Select(e => Guid.Parse(e!.BannedBy)),
        ];

        Dictionary<Guid, string> moderatorNames = (legacyModGuids.Count > 0) switch
        {
            true => await _db
                .Users.Where(u => legacyModGuids.Contains(u.Id))
                .ToDictionaryAsync(
                    u => u.Id,
                    u => string.IsNullOrEmpty(u.DisplayName) ? u.Username : u.DisplayName,
                    ct
                ),
            false => [],
        };

        List<CommunityBannedUserDto> items =
        [
            .. entries.Select(
                (entry, idx) =>
                {
                    string bannedBy = entry?.BannedBy ?? "";
                    if (
                        Guid.TryParse(bannedBy, out Guid guid)
                        && moderatorNames.TryGetValue(guid, out string? name)
                    )
                        bannedBy = name;

                    ConfigEntity cfg = banConfigs[idx];
                    return new CommunityBannedUserDto(
                        entry?.UserId ?? cfg.Key.Substring(4),
                        entry?.Username ?? "",
                        entry?.DisplayName ?? "",
                        entry?.ProfileImageUrl,
                        entry?.Reason ?? "",
                        bannedBy,
                        entry?.BannedAt ?? cfg.CreatedAt
                    );
                }
            ),
        ];

        bool hasMore = banConfigs.Count > request.Take;

        return Ok(
            new PaginatedResponse<CommunityBannedUserDto>
            {
                Data = items,
                NextPage = hasMore ? request.Page + 1 : null,
                HasMore = hasMore,
            }
        );
    }

    // ── User detail ──────────────────────────────────────────────────────────

    /// <summary>Get a single community member's profile, trust level, ban status, and recent chat activity.</summary>
    [RequireAction("community:read")]
    [HttpGet("{userId}")]
    [ProducesResponseType<StatusResponseDto<UserDetailDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUserDetail(
        string channelId,
        string userId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        // userId is the Twitch user id (the list DTOs) or the internal User.Id (the activity feed). A Twitch id is
        // numeric, so it never parses as a Guid.
        User? user = GuidUlidCodec.TryDecode(userId, out Guid internalId) switch
        {
            true => await _db.Users.FirstOrDefaultAsync(u => u.Id == internalId, ct),
            false => await _db.Users.FirstOrDefaultAsync(u => u.TwitchUserId == userId, ct),
        };
        if (user?.TwitchUserId is null)
            return NotFoundResponse("User not found.");
        userId = user.TwitchUserId;

        var messageStats = await _db
            .ChatMessages.WrittenByPeople()
            .Where(m => m.BroadcasterId == broadcasterId && m.UserId == userId)
            .GroupBy(m => 1)
            .Select(g => new
            {
                Count = g.Count(),
                FirstSeen = g.Min(m => m.CreatedAt),
                LastSeen = g.Max(m => m.CreatedAt),
            })
            .FirstOrDefaultAsync(ct);

        List<ActivityDto> recentMessages = await _db
            .ChatMessages.WrittenByPeople()
            .Where(m => m.BroadcasterId == broadcasterId && m.UserId == userId)
            .OrderByDescending(m => m.CreatedAt)
            .Take(10)
            .Select(m => new ActivityDto(
                m.IsCommand ? "command" : "message",
                m.Message,
                m.CreatedAt
            ))
            .ToListAsync(ct);

        bool isModerator = await _db.ChannelModerators.AnyAsync(
            cm => cm.ChannelId == broadcasterId && cm.User.TwitchUserId == userId,
            ct
        );

        ConfigEntity? trustConfig = await _db.Configurations.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId && c.Key == $"trust:{userId}",
            ct
        );

        string trustLevel = trustConfig?.Value ?? (isModerator ? "moderator" : "viewer");

        ConfigEntity? banConfig = await _db.Configurations.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId && c.Key == $"ban:{userId}",
            ct
        );

        bool isBanned = banConfig is not null;

        ViewerProfile? profile = await _db
            .ViewerProfiles.AsNoTracking()
            .FirstOrDefaultAsync(
                p => p.BroadcasterId == broadcasterId && p.ViewerTwitchUserId == userId,
                ct
            );

        List<BanRecordDto> banHistory = [];
        if (banConfig?.Value is not null)
        {
            BanEntry? entry = JsonSerializer.Deserialize<BanEntry>(banConfig.Value, JsonOptions);
            if (entry is not null)
            {
                banHistory.Add(
                    new($"ban:{userId}", entry.BannedBy, entry.Reason, entry.BannedAt, null)
                );
            }
        }

        TwitchBroadcasterSubscription? subscription = null;
        Result<TwitchPage<TwitchBroadcasterSubscription>> subscriptionPage =
            await _subscriptions.GetBroadcasterSubscriptionsAsync(
                broadcasterId,
                [userId],
                new(PageSize: 1),
                ct
            );
        if (subscriptionPage.IsSuccess)
            subscription = subscriptionPage.Value.Items.FirstOrDefault(s => s.UserId == userId);

        UserDetailDto detail = new(
            user.TwitchUserId!,
            user.Id,
            user.Username,
            user.DisplayName,
            user.ProfileImageUrl,
            messageStats?.Count ?? 0,
            profile is null ? 0 : profile.TotalWatchSeconds / 3600.0,
            profile is null ? 0 : (int)profile.TotalCommandsUsed,
            trustLevel,
            isBanned,
            EarliestSeen(messageStats?.FirstSeen, profile),
            await LastSeenBeforeLiveStreamAsync(broadcasterId, userId, profile, ct),
            recentMessages,
            banHistory,
            await AskTwitchIsVipAsync(broadcasterId, userId, ct),
            await AskTwitchIsModeratorAsync(broadcasterId, userId, ct),
            await NewestMessageSaysArtistAsync(broadcasterId, userId, ct),
            subscriptionPage.IsSuccess ? subscription is not null : null,
            subscriptionPage.IsSuccess ? subscription?.IsGift ?? false : null,
            subscription is { IsGift: true } ? subscription.GifterName : null
        );

        return Ok(new StatusResponseDto<UserDetailDto> { Data = detail });
    }

    /// <summary>Whether the badges on the user's newest chat message here include Twitch's artist badge; null when they have no message.</summary>
    private async Task<bool?> NewestMessageSaysArtistAsync(
        Guid broadcasterId,
        string twitchUserId,
        CancellationToken ct
    )
    {
        List<ChatBadge>? badges = await _db
            .ChatMessages.AsNoTracking()
            .WrittenByPeople()
            .Where(m => m.BroadcasterId == broadcasterId && m.UserId == twitchUserId)
            .OrderByDescending(m => m.CreatedAt)
            .Select(m => m.Badges)
            .FirstOrDefaultAsync(ct);
        return badges?.Any(b => b.IsArtist);
    }

    /// <summary>Whether Twitch lists the user as a VIP of the channel; null when Twitch could not answer.</summary>
    private async Task<bool?> AskTwitchIsVipAsync(
        Guid broadcasterId,
        string twitchUserId,
        CancellationToken ct
    )
    {
        Result<TwitchPage<TwitchVip>> vips = await _moderators.GetVipsByUserIdAsync(
            broadcasterId,
            [twitchUserId],
            ct
        );
        return vips.IsSuccess ? vips.Value.Items.Any(v => v.UserId == twitchUserId) : null;
    }

    /// <summary>Whether Twitch lists the user as a moderator of the channel; null when Twitch could not answer.</summary>
    private async Task<bool?> AskTwitchIsModeratorAsync(
        Guid broadcasterId,
        string twitchUserId,
        CancellationToken ct
    )
    {
        Result<TwitchPage<TwitchModerator>> moderators =
            await _moderators.GetModeratorsByUserIdAsync(broadcasterId, [twitchUserId], ct);
        return moderators.IsSuccess switch
        {
            true => moderators.Value.Items.Any(m => m.UserId == twitchUserId),
            false => null,
        };
    }

    // ── Set trust level ───────────────────────────────────────────────────────

    /// <summary>Set a community member's trust level for a channel.</summary>
    [RequireAction("community:trust:write")]
    [HttpPut("{userId}/trust")]
    [ProducesResponseType<StatusResponseDto<UserDetailDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetTrustLevel(
        string channelId,
        string userId,
        [FromBody] SetTrustLevelRequest request,
        CancellationToken ct
    )
    {
        Guid? broadcasterId = Guid.TryParse(channelId, out Guid g) ? g : null;

        ConfigEntity? config = await _db.Configurations.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId && c.Key == $"trust:{userId}",
            ct
        );

        if (config is null)
        {
            _db.Configurations.Add(
                new()
                {
                    BroadcasterId = broadcasterId,
                    Key = $"trust:{userId}",
                    Value = request.Level,
                }
            );
        }
        else
        {
            config.Value = request.Level;
        }

        await _db.SaveChangesAsync(ct);

        return await GetUserDetail(channelId, userId, ct);
    }

    // ── Ban user ──────────────────────────────────────────────────────────────

    /// <summary>Ban a user from the channel via Twitch and record the ban locally with reason and moderator identity.</summary>
    [RequireAction("moderation:ban")]
    [HttpPost("{userId}/ban")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> BanUser(
        string channelId,
        string userId,
        [FromBody] BanRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        string moderatorId = AuditActorId(_currentUser);

        // Resolve moderator display name so ban records store human-readable identity.
        User? moderator = Guid.TryParse(moderatorId, out Guid modGuid) switch
        {
            true => await _db.Users.FirstOrDefaultAsync(u => u.Id == modGuid, ct),
            false => null,
        };
        string bannedByName = moderator?.DisplayName ?? moderator?.Username ?? moderatorId;

        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        // userId is the Twitch user string id (as exposed by the list DTOs). The same service path as the
        // moderation page: it refuses the streamer and the bot, bans, and writes the mod log.
        Result<ModerationActionResult> banResult = await _moderationService.BanAsync(
            channelId,
            operatorUserId,
            userId,
            request.Reason,
            moderatorId,
            ct
        );

        if (banResult.IsFailure)
            return ResultResponse(banResult);

        User? user = await _db.Users.FirstOrDefaultAsync(u => u.TwitchUserId == userId, ct);

        BanEntry entry = new(
            userId,
            user?.Username ?? "",
            user?.DisplayName ?? "",
            user?.ProfileImageUrl,
            request.Reason,
            bannedByName,
            _timeProvider.GetUtcNow().UtcDateTime
        );

        ConfigEntity? existing = await _db.Configurations.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId && c.Key == $"ban:{userId}",
            ct
        );

        string json = JsonSerializer.Serialize(entry, JsonOptions);

        if (existing is null)
        {
            _db.Configurations.Add(
                new()
                {
                    BroadcasterId = broadcasterId,
                    Key = $"ban:{userId}",
                    Value = json,
                }
            );
        }
        else
        {
            existing.Value = json;
        }

        await _db.SaveChangesAsync(ct);

        return NoContent();
    }

    // ── Unban user ────────────────────────────────────────────────────────────

    /// <summary>Unban a user from the channel via Twitch and clear the local ban record.</summary>
    [RequireAction("moderation:unban")]
    [NotDestructive(
        "Lifts a ban - a moderation state change that destroys no rows and is re-appliable."
    )]
    [HttpDelete("{userId}/ban")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> UnbanUser(
        string channelId,
        string userId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        // The same service path as the ban: signed by the same account, and written to the mod log.
        Result<ModerationActionResult> unbanResult = await _moderationService.UnbanAsync(
            channelId,
            operatorUserId,
            userId,
            AuditActorId(_currentUser),
            ct
        );

        if (unbanResult.IsFailure)
            return ResultResponse(unbanResult);

        ConfigEntity? config = await _db.Configurations.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId && c.Key == $"ban:{userId}",
            ct
        );

        if (config is not null)
        {
            _db.Configurations.Remove(config);
            await _db.SaveChangesAsync(ct);
        }

        return NoContent();
    }

    // ── Add VIP ───────────────────────────────────────────────────────────────

    /// <summary>Grant a user VIP status in the channel.</summary>
    [RequireAction("moderation:vip")]
    [HttpPost("{userId}/vip")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> AddVip(string channelId, string userId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result result = await _moderators.AddVipAsync(broadcasterId, userId, ct);
        return result.IsFailure ? ResultResponse(result) : NoContent();
    }

    // ── Remove VIP ────────────────────────────────────────────────────────────

    /// <summary>Revoke a user's VIP status in the channel.</summary>
    [RequireAction("moderation:vip")]
    [NotDestructive(
        "Removes VIP standing - a moderation state change that destroys no rows and is re-appliable."
    )]
    [HttpDelete("{userId}/vip")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RemoveVip(
        string channelId,
        string userId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result result = await _moderators.RemoveVipAsync(broadcasterId, userId, ct);
        return result.IsFailure ? ResultResponse(result) : NoContent();
    }

    // ── Self community standing ───────────────────────────────────────────────

    /// <summary>Returns the calling user's community standing in the given channel.</summary>
    [HttpGet("me/standing")]
    [ProducesResponseType<StatusResponseDto<SelfStandingDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetMyStanding(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        if (!_currentUser.IsAuthenticated || _currentUser.UserId is null)
            return UnauthorizedResponse("Not authenticated.");

        if (!Guid.TryParse(_currentUser.UserId, out Guid callerId))
            return UnauthorizedResponse("Invalid user id.");

        Domain.Identity.Enums.CommunityStanding standing = Domain
            .Identity
            .Enums
            .CommunityStanding
            .Everyone;
        Result<Domain.Identity.Enums.CommunityStanding> standingResult =
            await _communityStanding.GetStandingAsync(broadcasterId, callerId, ct);
        if (standingResult.IsSuccess)
            standing = standingResult.Value;

        return Ok(
            new StatusResponseDto<SelfStandingDto>
            {
                Data = new(standing.ToString(), (int)standing),
            }
        );
    }

    public record SelfStandingDto(string Standing, int LevelValue);
}
