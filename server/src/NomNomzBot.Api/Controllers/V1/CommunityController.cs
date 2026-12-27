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
using NomNomzBot.Application.Community;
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
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Dashboard.Stats;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Moderation;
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
    private readonly StreamBanFilter _banFilter;
    private readonly IRoleResolver _roles;
    private readonly IActionAuthorizationService _authorization;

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
        IModerationService moderationService,
        StreamBanFilter banFilter,
        IRoleResolver roles,
        IActionAuthorizationService authorization
    )
    {
        _roles = roles;
        _authorization = authorization;
        _banFilter = banFilter;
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

    // ── The people of this channel ────────────────────────────────────────────

    private sealed record ChatStats(int MessageCount, DateTime FirstSeen, DateTime LastSeen);

    /// <summary>What the bot knows of a set of accounts. An account is always a platform and its id.</summary>
    private sealed record PeopleHere(
        Dictionary<(string Platform, string Id), User> Users,
        Dictionary<(string Platform, string Id), ChatStats> Chat,
        Dictionary<Guid, ViewerProfile> Profiles
    )
    {
        public User? UserOf((string Platform, string Id) account) =>
            Users.GetValueOrDefault(account);

        /// <summary>The person's counters here; null when nothing was counted yet.</summary>
        public ViewerProfile? ProfileOf((string Platform, string Id) account) =>
            UserOf(account) is { } user ? Profiles.GetValueOrDefault(user.Id) : null;

        public DateTime? LastSeen((string Platform, string Id) account) =>
            NewestSeen(Chat.GetValueOrDefault(account)?.LastSeen, ProfileOf(account));

        /// <summary>"moderator" for a moderator of the channel, else <paramref name="otherwise"/>.</summary>
        public string StandingOf(
            (string Platform, string Id) account,
            HashSet<Guid> moderators,
            string otherwise
        ) => UserOf(account) is { } user && moderators.Contains(user.Id) ? "moderator" : otherwise;

        public CommunityUserDto Row(
            (string Platform, string Id) account,
            string trustLevel,
            bool isBanned,
            string platformLogin = "",
            string platformName = ""
        )
        {
            User? user = UserOf(account);
            ChatStats? stats = Chat.GetValueOrDefault(account);
            ViewerProfile? profile = ProfileOf(account);
            return new(
                account.Id,
                account.Platform,
                user?.Id,
                user?.Username ?? platformLogin,
                user?.DisplayName ?? platformName,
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
        }
    }

    private async Task<PeopleHere> LoadPeopleAsync(
        Guid broadcasterId,
        IReadOnlyCollection<(string Platform, string Id)> accounts,
        CancellationToken ct
    )
    {
        if (accounts.Count == 0)
            return new([], [], []);

        Dictionary<(string Platform, string Id), User> users = await _db.HoldersOfAccountsAsync(
            _db.Users.AsNoTracking(),
            accounts,
            ct
        );

        List<string> ids = [.. accounts.Select(account => account.Id).Distinct()];
        Dictionary<(string Platform, string Id), ChatStats> chat = (
            await _db
                .ChatMessages.WrittenByPeople()
                .Where(m => m.BroadcasterId == broadcasterId && ids.Contains(m.UserId))
                .GroupBy(m => new { m.Provider, m.UserId })
                .Select(g => new
                {
                    g.Key.Provider,
                    g.Key.UserId,
                    MessageCount = g.Count(),
                    FirstSeen = g.Min(m => m.CreatedAt),
                    LastSeen = g.Max(m => m.CreatedAt),
                })
                .ToListAsync(ct)
        ).ToDictionary(
            row => (row.Provider, row.UserId),
            row => new ChatStats(row.MessageCount, row.FirstSeen, row.LastSeen)
        );

        List<Guid> userIds = [.. users.Values.Select(user => user.Id).Distinct()];
        List<ViewerProfile> found = await _db
            .ViewerProfiles.AsNoTracking()
            .Where(p => p.BroadcasterId == broadcasterId && userIds.Contains(p.ViewerUserId))
            .ToListAsync(ct);
        Dictionary<Guid, ViewerProfile> profiles = [];
        foreach (ViewerProfile profile in found)
            profiles[profile.ViewerUserId] = profile;

        return new(users, chat, profiles);
    }

    /// <summary>The same for a page Twitch sent, which holds Twitch ids only.</summary>
    private Task<PeopleHere> LoadTwitchPeopleAsync(
        Guid broadcasterId,
        IEnumerable<string> twitchUserIds,
        CancellationToken ct
    ) => LoadPeopleAsync(broadcasterId, [.. twitchUserIds.Select(OnTwitch)], ct);

    private static (string Platform, string Id) OnTwitch(string id) =>
        (AuthEnums.Platform.Twitch, id);

    /// <summary>The account each profile was made for. A profile whose person holds no account is left out.</summary>
    private async Task<List<(string Platform, string Id)>> AccountsOfProfilesAsync(
        IQueryable<ViewerProfile> profiles,
        CancellationToken ct
    )
    {
        ILookup<Guid, (string Platform, string Id)> accounts = await _db.AccountsOfAsync(
            profiles.Select(p => p.ViewerUserId),
            ct
        );
        var numbers = await profiles
            .Select(p => new { p.ViewerUserId, p.ViewerTwitchUserId })
            .ToListAsync(ct);

        return
        [
            .. numbers
                .Where(row => accounts.Contains(row.ViewerUserId))
                .Select(row =>
                    accounts[row.ViewerUserId]
                        .Where(account => account.Id == row.ViewerTwitchUserId)
                        .DefaultIfEmpty(accounts[row.ViewerUserId].First())
                        .First()
                ),
        ];
    }

    private IQueryable<Guid> ModeratorsOf(Guid broadcasterId) =>
        _db.ChannelModerators.Where(cm => cm.ChannelId == broadcasterId).Select(cm => cm.UserId);

    private async Task<List<(string Platform, string Id)>> ModeratorAccountsAsync(
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        ILookup<Guid, (string Platform, string Id)> accounts = await _db.AccountsOfAsync(
            ModeratorsOf(broadcasterId),
            ct
        );
        return [.. accounts.Select(held => held.First())];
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
        IQueryable<ChatMessage> linesOfPerson,
        Guid broadcasterId,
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

        DateTime? lastChat = await linesOfPerson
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
        // The person's id on Platform (the moderation / trust / VIP / TTS-voice inputs all consume this).
        string Id,
        // twitch, kick or youtube. Two platforms can hand out the same id, so a client sends both.
        string Platform,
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
        // The person's id on Platform (as the list DTOs expose it).
        string Id,
        string Platform,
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
        // (missing token or scope, or an error) or the person is on another platform — never a guess.
        bool? IsVip,
        bool? IsModerator,
        // Twitch has no artist list, so this reads the badges on the person's newest chat message here: true or
        // false from that message, null when the person has no message — never a guess.
        bool? IsArtist,
        // Asked of Twitch for this one user: subscribed or not, whether the sub was gifted and by whom; null when
        // Twitch could not answer (missing token or scope) or the person is on another platform — never a guess.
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
    /// Minimal option projection for the "pick a viewer" autocomplete inputs. <c>Id</c> is the id on
    /// <c>Platform</c> (never the internal <c>User.Id</c> Guid), so only the two together name a person;
    /// <c>Label</c> is the display name, <c>SubLabel</c> the username.
    /// </summary>
    /// <remarks>
    /// <c>ImageUrl</c> is the stored profile picture (null when the bot has none). <c>InChannel</c> is true
    /// when the person chatted here or has a tracked <see cref="ViewerProfile"/> here. Public identity only —
    /// nothing from another channel.
    /// </remarks>
    public record ViewerOptionDto(
        string Id,
        string Label,
        string SubLabel,
        string? ImageUrl,
        bool InChannel,
        string Platform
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

    // ── Viewer autocomplete ──────────────────────────────────────────────────

    /// <summary>
    /// Autocomplete search over the channel's known viewers — the users who have chatted in this channel or
    /// carry a tracked <see cref="ViewerProfile"/> — by username or display name. Powers the "pick a viewer"
    /// inputs that feed moderation, trust, VIP, and TTS-voice assignment; each option's id is the Twitch user
    /// id those flows consume. An empty query returns the first page of viewers ordered by display name.
    /// <c>scope=all</c> searches every user the bot knows, on every platform and in any channel; each option
    /// says its platform and whether the person is known in this channel. Someone on another platform than
    /// Twitch who is not known in this channel shows only to a caller who may give roles here.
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

        // A "channel viewer" is a User who has chatted here on Twitch or has a tracked ViewerProfile here.
        // An erased person can keep an account id for a ban that must stand; no search ever shows it.
        IQueryable<User> known = _db.Users.Where(u => u.TwitchUserId != null && !u.IsAnonymized);
        IQueryable<ChatMessage> peopleLines = _db
            .ChatMessages.WrittenByPeople()
            .Where(m => m.Provider == AuthEnums.Platform.Twitch);
        IQueryable<User> viewers = (reach == "all") switch
        {
            true => known,
            false => known.Where(u =>
                peopleLines.Any(m => m.BroadcasterId == broadcasterId && m.UserId == u.TwitchUserId)
                || _db.ViewerProfiles.Any(p =>
                    p.BroadcasterId == broadcasterId && p.ViewerUserId == u.Id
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
                        p.BroadcasterId == broadcasterId && p.ViewerUserId == u.Id
                    ),
                AuthEnums.Platform.Twitch
            ))
            .ToListAsync(ct);

        if (reach == "all" && term.Length > 0)
        {
            List<ViewerOptionDto> elsewhere = await SearchOtherPlatformsAsync(
                broadcasterId,
                term,
                take,
                ct
            );
            options =
            [
                .. options
                    .Concat(elsewhere)
                    .OrderBy(option => option.Label, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(option => option.Platform, StringComparer.Ordinal)
                    .Take(take),
            ];
        }

        return Ok(new StatusResponseDto<List<ViewerOptionDto>> { Data = options });
    }

    private async Task<List<ViewerOptionDto>> SearchOtherPlatformsAsync(
        Guid broadcasterId,
        string term,
        int take,
        CancellationToken ct
    )
    {
        bool seesEveryone = await MayGiveRolesAsync(broadcasterId, ct);
        IQueryable<ChatMessage> lines = _db
            .ChatMessages.WrittenByPeople()
            .Where(line => line.BroadcasterId == broadcasterId);

        return await _db
            .UserIdentities.AsNoTracking()
            .Where(account =>
                account.Provider != AuthEnums.Platform.Twitch
                && (
                    account.ProviderUsername.ToLower().Contains(term)
                    || (
                        account.ProviderDisplayName != null
                        && account.ProviderDisplayName.ToLower().Contains(term)
                    )
                )
            )
            .Select(account => new
            {
                Account = account,
                Name = account.ProviderDisplayName ?? account.ProviderUsername,
                InChannel = lines.Any(line =>
                    line.Provider == account.Provider && line.UserId == account.ProviderUserId
                )
                    || _db.ViewerProfiles.Any(profile =>
                        profile.BroadcasterId == broadcasterId
                        && profile.ViewerUserId == account.UserId
                    ),
            })
            .Where(found => seesEveryone || found.InChannel)
            .OrderBy(found => found.Name)
            .Take(take)
            .Select(found => new ViewerOptionDto(
                found.Account.ProviderUserId,
                found.Name,
                found.Account.ProviderUsername,
                found.Account.ProviderAvatarUrl,
                found.InChannel,
                found.Account.Provider
            ))
            .ToListAsync(ct);
    }

    // Compares the levels itself: AuthorizeActionAsync logs a denied try, and a moderator who types a name tried nothing.
    private async Task<bool> MayGiveRolesAsync(Guid broadcasterId, CancellationToken ct)
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid caller))
            return false;

        Result<int> needed = await _authorization.GetEffectiveLevelAsync(
            broadcasterId,
            "roles:manage",
            ct
        );
        Result<int> held = await _roles.ResolveEffectiveLevelAsync(caller, broadcasterId, ct);
        return needed.IsSuccess && held.IsSuccess && held.Value >= needed.Value;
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

        HashSet<Guid> moderators = await ModeratorsOf(broadcasterId).ToHashSetAsync(ct);
        BannedPeople bans = await _banFilter.ForChannelAsync(broadcasterId, ct);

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
            // A Twitch failure is an error the dashboard can retry, never a list with nobody in it.
            if (subPage.IsFailure)
                return ResultResponse(subPage);

            IReadOnlyList<TwitchBroadcasterSubscription> subs = subPage.Value.Items;
            string? subNextCursor = subPage.Value.NextCursor;
            PeopleHere subscribers = await LoadTwitchPeopleAsync(
                broadcasterId,
                subs.Select(s => s.UserId),
                ct
            );
            List<CommunityUserDto> subItems =
            [
                .. subs.Select(s =>
                    subscribers.Row(
                        OnTwitch(s.UserId),
                        subscribers.StandingOf(OnTwitch(s.UserId), moderators, "subscriber"),
                        bans.HasAccount(AuthEnums.Platform.Twitch, s.UserId),
                        platformLogin: s.UserLogin,
                        platformName: s.UserName
                    ) with
                    {
                        Gifted = s.IsGift,
                        Gifter = s.IsGift ? s.GifterName : null,
                    }
                ),
            ];

            return Ok(
                new PaginatedResponse<CommunityUserDto>
                {
                    Data = subItems,
                    HasMore = subNextCursor is not null,
                    NextPage = subNextCursor is not null ? request.Page + 1 : null,
                    NextCursor = subNextCursor,
                    Total = subPage.Value.Total,
                }
            );
        }

        // Followers tab: cursor-based pagination directly from Twitch (the sub-client resolves the tenant
        // Guid → Twitch id internally).
        if (string.Equals(role, "follower", StringComparison.OrdinalIgnoreCase))
        {
            Result<TwitchPage<TwitchChannelFollower>> followerPage =
                await _channels.GetChannelFollowersAsync(
                    broadcasterId,
                    new(After: cursor, PageSize: request.Take),
                    ct
                );
            if (followerPage.IsFailure)
                return ResultResponse(followerPage);

            IReadOnlyList<TwitchChannelFollower> followers = followerPage.Value.Items;
            string? nextCursor = followerPage.Value.NextCursor;
            int total = followerPage.Value.Total;

            PeopleHere followingPeople = await LoadTwitchPeopleAsync(
                broadcasterId,
                followers.Select(f => f.UserId),
                ct
            );
            List<CommunityUserDto> followerItems =
            [
                .. followers.Select(f =>
                    followingPeople.Row(
                        OnTwitch(f.UserId),
                        followingPeople.StandingOf(OnTwitch(f.UserId), moderators, "viewer"),
                        bans.HasAccount(AuthEnums.Platform.Twitch, f.UserId),
                        platformLogin: f.UserLogin,
                        platformName: f.UserName
                    )
                ),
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
            if (vipPage.IsFailure)
                return ResultResponse(vipPage);

            IReadOnlyList<TwitchVip> pagedVips = vipPage.Value.Items;
            string? vipNextCursor = vipPage.Value.NextCursor;
            int vipTotal = await CountVipsAsync(broadcasterId, ct);

            PeopleHere vips = await LoadTwitchPeopleAsync(
                broadcasterId,
                pagedVips.Select(v => v.UserId),
                ct
            );
            List<CommunityUserDto> vipItems =
            [
                .. pagedVips.Select(v =>
                    vips.Row(
                        OnTwitch(v.UserId),
                        vips.StandingOf(OnTwitch(v.UserId), moderators, "vip"),
                        bans.HasAccount(AuthEnums.Platform.Twitch, v.UserId),
                        platformLogin: v.UserLogin,
                        platformName: v.UserName
                    )
                ),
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

        List<(string Platform, string Id)> candidates;

        if (string.Equals(role, "moderator", StringComparison.OrdinalIgnoreCase))
        {
            candidates = await ModeratorAccountsAsync(broadcasterId, ct);
        }
        else if (string.Equals(role, "regular", StringComparison.OrdinalIgnoreCase))
        {
            // A regular has been around and keeps talking: enough messages, first seen long enough ago (the
            // same 50 messages / 30 days the Regular trust tier asks for). Real ViewerProfile aggregates only.
            DateTime firstSeenBefore = _timeProvider
                .GetUtcNow()
                .UtcDateTime.AddDays(-RegularMinDays);
            candidates = await AccountsOfProfilesAsync(
                _db.ViewerProfiles.Where(p =>
                    p.BroadcasterId == broadcasterId
                    && p.TotalMessages >= RegularMinMessages
                    && p.FirstSeenAt != null
                    && p.FirstSeenAt <= firstSeenBefore
                ),
                ct
            );
        }
        else
        {
            // No role filter (all users): chatters + mods
            var chatted = await _db
                .ChatMessages.WrittenByPeople()
                .Where(m => m.BroadcasterId == broadcasterId)
                .Select(m => new { m.Provider, m.UserId })
                .Distinct()
                .ToListAsync(ct);

            // A viewer seen only by presence (in chat, never spoke) holds a stamped ViewerProfile.LastSeenAt.
            List<(string Platform, string Id)> present = await AccountsOfProfilesAsync(
                _db.ViewerProfiles.Where(p =>
                    p.BroadcasterId == broadcasterId && p.LastSeenAt != null
                ),
                ct
            );

            candidates =
            [
                .. chatted
                    .Select(row => (row.Provider, row.UserId))
                    .Union(await ModeratorAccountsAsync(broadcasterId, ct))
                    .Union(present),
            ];
        }

        int totalCount = candidates.Count;
        bool isRegularList = string.Equals(role, "regular", StringComparison.OrdinalIgnoreCase);
        PeopleHere people = await LoadPeopleAsync(broadcasterId, candidates, ct);

        // Default: the most recently seen first. sort=name: A to Z by display name. The never seen and the
        // nameless come last in both directions, and both sorts end in a stable id order.
        bool descending = PaginationParams.IsDescending(request.Order, natural: !sortByName);
        string? NameOf((string Platform, string Id) account)
        {
            User? user = people.UserOf(account);
            return string.IsNullOrEmpty(user?.DisplayName) ? user?.Username : user.DisplayName;
        }

        IOrderedEnumerable<(string Platform, string Id)> known = candidates.OrderBy(account =>
            sortByName ? NameOf(account) is null : people.LastSeen(account) is null
        );
        IOrderedEnumerable<(string Platform, string Id)> ordered = (sortByName, descending) switch
        {
            (true, false) => known.ThenBy(NameOf, StringComparer.OrdinalIgnoreCase),
            (true, true) => known.ThenByDescending(NameOf, StringComparer.OrdinalIgnoreCase),
            (false, false) => known.ThenBy(people.LastSeen),
            (false, true) => known.ThenByDescending(people.LastSeen),
        };
        List<(string Platform, string Id)> page =
        [
            .. ordered
                .ThenBy(account => account.Id, StringComparer.Ordinal)
                .ThenBy(account => account.Platform, StringComparer.Ordinal)
                .Skip(skip)
                .Take(request.Take + 1),
        ];

        Dictionary<string, string> trustConfigs = await _db
            .Configurations.Where(c =>
                c.BroadcasterId == broadcasterId && c.Key.StartsWith(PersonConfigKeys.TrustPrefix)
            )
            .ToDictionaryAsync(c => c.Key, c => c.Value ?? "viewer", ct);

        string unmoderated = isRegularList ? "regular" : "viewer";
        List<CommunityUserDto> items =
        [
            .. page.Take(request.Take)
                .Select(account =>
                {
                    string trustKey = PersonConfigKeys.Trust(account.Platform, account.Id);
                    string standing = people.StandingOf(account, moderators, unmoderated);
                    string trustLevel = trustConfigs.GetValueOrDefault(trustKey, standing);

                    return people.Row(
                        account,
                        trustLevel,
                        bans.HasAccount(account.Platform, account.Id)
                    );
                }),
        ];

        bool hasMore = page.Count > request.Take;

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

        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        // A row the newest unban overtook is no ban; it is left out before the page is cut.
        BannedPeople bans = await _banFilter.ForChannelAsync(broadcasterId, ct);
        List<ConfigEntity> rows = await _db
            .Configurations.AsNoTracking()
            .Where(c =>
                c.BroadcasterId == broadcasterId && c.Key.StartsWith(PersonConfigKeys.BanPrefix)
            )
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync(ct);
        List<ConfigEntity> banConfigs =
        [
            .. rows.Where(c =>
                {
                    (string platform, string id) = PersonConfigKeys.AccountOf(c.Key);
                    return bans.HasAccount(platform, id);
                })
                .Skip(skip)
                .Take(request.Take + 1),
        ];

        List<BanEntry?> entries =
        [
            .. banConfigs.Take(request.Take).Select(c => BanRecords.Read(c.Value)),
        ];

        // Collect any UUIDs stored as BannedBy (legacy records written before the display-name fix).
        HashSet<Guid> legacyModGuids =
        [
            .. entries
                .Select(e => Guid.TryParse(e?.BannedBy, out Guid id) ? id : Guid.Empty)
                .Where(id => id != Guid.Empty),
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
                        entry?.UserId ?? PersonConfigKeys.AccountOf(cfg.Key).Id,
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
        CancellationToken ct,
        [FromQuery] string platform = AuthEnums.Platform.Twitch
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        // userId is the id on the platform (the list DTOs) or the internal User.Id (the activity feed).
        PersonOnPlatform? person = await _db.FindPersonInRouteAsync(userId, platform, ct);
        return person switch
        {
            null => NotFoundResponse("User not found."),
            _ => await DetailOfAsync(broadcasterId, person, ct),
        };
    }

    private async Task<IActionResult> DetailOfAsync(
        Guid broadcasterId,
        PersonOnPlatform person,
        CancellationToken ct
    )
    {
        User user = person.User;
        string userId = person.Id;
        IQueryable<ChatMessage> lines = _db
            .ChatMessages.AsNoTracking()
            .WrittenByPeople()
            .Where(m =>
                m.BroadcasterId == broadcasterId
                && m.Provider == person.Platform
                && m.UserId == person.Id
            );

        var messageStats = await lines
            .GroupBy(m => 1)
            .Select(g => new
            {
                Count = g.Count(),
                FirstSeen = g.Min(m => m.CreatedAt),
                LastSeen = g.Max(m => m.CreatedAt),
            })
            .FirstOrDefaultAsync(ct);

        List<ActivityDto> recentMessages = await lines
            .OrderByDescending(m => m.CreatedAt)
            .Take(10)
            .Select(m => new ActivityDto(
                m.IsCommand ? "command" : "message",
                m.Message,
                m.CreatedAt
            ))
            .ToListAsync(ct);

        bool isModerator = await ModeratorsOf(broadcasterId).ContainsAsync(user.Id, ct);

        string trustKey = PersonConfigKeys.Trust(person.Platform, person.Id);
        ConfigEntity? trustConfig = await _db.Configurations.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId && c.Key == trustKey,
            ct
        );

        string trustLevel = trustConfig?.Value ?? (isModerator ? "moderator" : "viewer");

        BannedPeople bans = await _banFilter.ForChannelAsync(broadcasterId, ct);

        ViewerProfile? profile = await _db
            .ViewerProfiles.AsNoTracking()
            .FirstOrDefaultAsync(
                p => p.BroadcasterId == broadcasterId && p.ViewerUserId == user.Id,
                ct
            );

        IReadOnlyList<PastBan> pastBans = await _banFilter.HistoryAsync(
            broadcasterId,
            person.Platform,
            person.Id,
            ct
        );
        List<BanRecordDto> banHistory =
        [
            .. pastBans.Select(ban => new BanRecordDto(
                ban.Id,
                ban.BannedBy,
                ban.Reason,
                ban.BannedAt,
                ban.UnbannedAt
            )),
        ];

        TwitchRoles roles = (person.Platform == AuthEnums.Platform.Twitch) switch
        {
            true => await AskTwitchForRolesAsync(broadcasterId, userId, ct),
            false => new(null, null, null, null, null),
        };

        UserDetailDto detail = new(
            userId,
            person.Platform,
            user.Id,
            user.Username,
            user.DisplayName,
            user.ProfileImageUrl,
            messageStats?.Count ?? 0,
            profile is null ? 0 : profile.TotalWatchSeconds / 3600.0,
            profile is null ? 0 : (int)profile.TotalCommandsUsed,
            trustLevel,
            bans.HasAccount(person.Platform, person.Id),
            EarliestSeen(messageStats?.FirstSeen, profile),
            await LastSeenBeforeLiveStreamAsync(lines, broadcasterId, profile, ct),
            recentMessages,
            banHistory,
            roles.IsVip,
            roles.IsModerator,
            await NewestMessageSaysArtistAsync(lines, ct),
            roles.IsSubscriber,
            roles.Gifted,
            roles.Gifter
        );

        return Ok(new StatusResponseDto<UserDetailDto> { Data = detail });
    }

    /// <summary>Whether the badges on the person's newest chat message here include the artist badge; null when they have no message.</summary>
    private static async Task<bool?> NewestMessageSaysArtistAsync(
        IQueryable<ChatMessage> linesOfPerson,
        CancellationToken ct
    )
    {
        List<ChatBadge>? badges = await linesOfPerson
            .OrderByDescending(m => m.CreatedAt)
            .Select(m => m.Badges)
            .FirstOrDefaultAsync(ct);
        return badges?.Any(b => b.IsArtist);
    }

    /// <summary>What Twitch says of one person in the channel; null for each part it could not answer.</summary>
    private sealed record TwitchRoles(
        bool? IsVip,
        bool? IsModerator,
        bool? IsSubscriber,
        bool? Gifted,
        string? Gifter
    );

    private async Task<TwitchRoles> AskTwitchForRolesAsync(
        Guid broadcasterId,
        string twitchUserId,
        CancellationToken ct
    )
    {
        TwitchBroadcasterSubscription? subscription = null;
        Result<TwitchPage<TwitchBroadcasterSubscription>> page =
            await _subscriptions.GetBroadcasterSubscriptionsAsync(
                broadcasterId,
                [twitchUserId],
                new(PageSize: 1),
                ct
            );
        if (page.IsSuccess)
            subscription = page.Value.Items.FirstOrDefault(s => s.UserId == twitchUserId);

        return new(
            await AskTwitchIsVipAsync(broadcasterId, twitchUserId, ct),
            await AskTwitchIsModeratorAsync(broadcasterId, twitchUserId, ct),
            page.IsSuccess ? subscription is not null : null,
            page.IsSuccess ? subscription?.IsGift ?? false : null,
            subscription is { IsGift: true } ? subscription.GifterName : null
        );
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
        CancellationToken ct,
        [FromQuery] string platform = AuthEnums.Platform.Twitch
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        PersonOnPlatform? person = await _db.FindPersonInRouteAsync(userId, platform, ct);
        if (person is null)
            return NotFoundResponse("User not found.");

        string trustKey = PersonConfigKeys.Trust(person.Platform, person.Id);
        ConfigEntity? config = await _db.Configurations.FirstOrDefaultAsync(
            c => c.BroadcasterId == broadcasterId && c.Key == trustKey,
            ct
        );

        if (config is null)
        {
            _db.Configurations.Add(
                new()
                {
                    BroadcasterId = broadcasterId,
                    Key = trustKey,
                    Value = request.Level,
                }
            );
        }
        else
        {
            config.Value = request.Level;
        }

        await _db.SaveChangesAsync(ct);

        return await DetailOfAsync(broadcasterId, person, ct);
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
        if (!Guid.TryParse(channelId, out _))
            return BadRequestResponse("Invalid channel id.");

        if (!Guid.TryParse(_currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();

        // userId is an id on the channel's own platform, because that is where the ban lands. The same service
        // path as the moderation page: it refuses the streamer and the bot, bans, and writes the mod log.
        Result<ModerationActionResult> banResult = await _moderationService.BanAsync(
            channelId,
            operatorUserId,
            userId,
            request.Reason,
            AuditActorId(_currentUser),
            ct
        );

        return banResult.IsFailure ? ResultResponse(banResult) : NoContent();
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
        if (!Guid.TryParse(channelId, out _))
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

        return unbanResult.IsFailure ? ResultResponse(unbanResult) : NoContent();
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

        CommunityStanding standing = CommunityStanding.Everyone;
        Result<CommunityStanding> standingResult = await _communityStanding.GetStandingAsync(
            broadcasterId,
            callerId,
            ct
        );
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
