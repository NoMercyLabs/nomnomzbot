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
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Models;
using NomNomzBot.Api.Pagination;
using NomNomzBot.Api.RateLimiting;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Contracts.YouTube;
using NomNomzBot.Application.Dashboard.Dtos;
using NomNomzBot.Application.Dashboard.Services;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>Aggregated per-channel stats and activity feed for the dashboard home screen.</summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/dashboard")]
[Authorize]
[Tags("Dashboard")]
public class DashboardController : BaseController
{
    private readonly IChannelRegistry _registry;
    private readonly IChannelService _channelService;
    private readonly IApplicationDbContext _db;
    private readonly ITwitchChannelsApi _channels;
    private readonly ITwitchSubscriptionsApi _subscriptions;
    private readonly IActivityReplayService _activityReplay;
    private readonly IStreamStatsService _streamStats;
    private readonly IYouTubeQuotaBudget _youTubeQuota;
    private readonly IYouTubeChannelStatsService _youTubeStats;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DashboardController> _logger;

    public DashboardController(
        IChannelRegistry registry,
        IChannelService channelService,
        IApplicationDbContext db,
        ITwitchChannelsApi channels,
        ITwitchSubscriptionsApi subscriptions,
        IActivityReplayService activityReplay,
        IStreamStatsService streamStats,
        IYouTubeQuotaBudget youTubeQuota,
        IYouTubeChannelStatsService youTubeStats,
        TimeProvider timeProvider,
        ILogger<DashboardController> logger
    )
    {
        _youTubeQuota = youTubeQuota;
        _youTubeStats = youTubeStats;
        _registry = registry;
        _channelService = channelService;
        _db = db;
        _channels = channels;
        _subscriptions = subscriptions;
        _activityReplay = activityReplay;
        _streamStats = streamStats;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    // ── DTOs ──────────────────────────────────────────────────────────────────

    public record ActivityEventDto(
        string Id,
        string Type,
        string? UserId,
        string? Username,
        string? Data,
        DateTime Timestamp,
        // The actor's id on Platform (with it, the profile dialog key) and chat color.
        string? TwitchUserId = null,
        string? Color = null,
        // False for a row a replay cannot show again (a supporter tip, a shoutout attempt).
        bool CanReplay = false,
        string Platform = AuthEnums.Platform.Twitch
    );

    /// <summary>What a replay actually re-performed — every count is real work, and 0 is a valid, truthful
    /// outcome (e.g. the response is disabled, or every subscribed widget was removed since the alert fired),
    /// never disguised as a full success. EventsReplayed is 1, or 1 + each named recipient of a gift bomb.</summary>
    public record ReplayActivityResultDto(
        int EventsReplayed,
        int ChatMessagesSent,
        int TtsQueued,
        int OverlaysShown,
        int WidgetsNotified,
        int StepsSkipped = 0
    );

    /// <summary>
    /// Returns a live stats snapshot for the given channel.
    /// Uses the in-memory ChannelContext when the bot is connected; falls back to DB otherwise.
    /// </summary>
    [HttpGet("{channelId}/stats")]
    [RequireAction("dashboard:read")]
    [ProducesResponseType<StatusResponseDto<DashboardStatsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStats(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");

        // Fetch follower count and channel info sequentially — both calls resolve the Twitch channel
        // ID via TwitchIdentityResolver which uses the scoped DbContext. Running them in parallel via
        // Task.WhenAll causes "A second operation was started on this context instance" because EF Core
        // DbContext is not thread-safe. Sequential execution is safe and still fast (<500 ms each).
        int followerCount = 0;
        int subscriberCount = 0;
        string? twitchTitle = null;
        string? twitchGame = null;

        try
        {
            Result<int> followerResult = await _channels.GetChannelFollowerCountAsync(tenantId, ct);
            followerCount = followerResult.IsSuccess ? followerResult.Value : 0;
            if (followerResult.IsFailure)
                _logger.LogWarning(
                    "Dashboard stats: follower count failed for {BroadcasterId}: {Error} ({Code}) — reporting 0",
                    tenantId,
                    followerResult.ErrorMessage,
                    followerResult.ErrorCode
                );

            Result<int> subscriberResult = await _subscriptions.GetSubscriberCountAsync(
                tenantId,
                ct
            );
            subscriberCount = subscriberResult.IsSuccess ? subscriberResult.Value : 0;
            if (subscriberResult.IsFailure)
                _logger.LogWarning(
                    "Dashboard stats: subscriber count failed for {BroadcasterId}: {Error} ({Code}) — reporting 0",
                    tenantId,
                    subscriberResult.ErrorMessage,
                    subscriberResult.ErrorCode
                );

            // Channel info uses app token (no scope required) — always shows the real Twitch title/game.
            Result<TwitchChannelInformation> channelInfoResult =
                await _channels.GetChannelInformationAsync(tenantId, ct);
            twitchTitle = channelInfoResult.IsSuccess ? channelInfoResult.Value.Title : null;
            twitchGame = channelInfoResult.IsSuccess ? channelInfoResult.Value.GameName : null;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(
                ex,
                "Dashboard stats: Helix calls failed for {BroadcasterId} — returning degraded stats",
                tenantId
            );
        }

        // Today's local counters (UTC day) — real rows, never Helix-dependent: distinct hashed chatters
        // and the supporter events the new ingest recorded. A mixed-currency day reports the count with a
        // NULL amount rather than a meaningless cross-currency sum.
        DateOnly today = DateOnly.FromDateTime(_timeProvider.GetUtcNow().UtcDateTime);
        DateTime todayStart = today.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        int chattersToday = await _db.ChannelChatterDays.CountAsync(
            c => c.BroadcasterId == tenantId && c.ActivityDate == today,
            ct
        );
        List<(long? Amount, string? Currency)> supporterToday =
        [
            .. (
                await _db
                    .SupporterEvents.Where(e =>
                        e.BroadcasterId == tenantId && e.ReceivedAt >= todayStart
                    )
                    .Select(e => new { e.AmountMinor, e.Currency })
                    .ToListAsync(ct)
            ).Select(e => (e.AmountMinor, e.Currency)),
        ];
        int supporterEventsToday = supporterToday.Count;
        (long? supporterAmountToday, string? supporterCurrency) = AggregateSupporterAmounts(
            supporterToday
        );

        List<string> platformsLive = await ResolvePlatformsLiveAsync(_db, tenantId, ct);
        int? youTubeQuotaRemaining = await ResolveYouTubeQuotaAsync(
            _db,
            _youTubeQuota,
            tenantId,
            ct
        );
        int? youTubeSubscribers = await ResolveYouTubeSubscribersAsync(_youTubeStats, tenantId, ct);

        bool hasStream = StreamWindowStart(_db.Streams, tenantId, 1) is not null;

        ChannelContext? ctx = _registry.Get(tenantId);

        if (ctx is not null)
        {
            long? uptime = (ctx is { IsLive: true, WentLiveAt: not null }) switch
            {
                true => (long)(_timeProvider.GetUtcNow() - ctx.WentLiveAt.Value).TotalSeconds,
                false => null,
            };

            // Live viewer count is kept fresh in the registry by StreamStatusPollingService — populated at startup
            // and refreshed every couple of minutes — so no per-request Helix call is needed here (0 when offline).
            int viewerCount = ctx.ViewerCount;

            DashboardStatsDto stats = new()
            {
                IsLive = ctx.IsLive,
                HasStream = hasStream,
                StreamTitle = twitchTitle ?? ctx.CurrentTitle,
                GameName = twitchGame ?? ctx.CurrentGame,
                ViewerCount = viewerCount,
                FollowerCount = followerCount,
                SubscriberCount = subscriberCount,
                ChattersToday = chattersToday,
                SupporterEventsToday = supporterEventsToday,
                SupporterAmountMinorToday = supporterAmountToday,
                SupporterCurrency = supporterCurrency,
                PlatformsLive = platformsLive,
                YouTubeQuotaRemaining = youTubeQuotaRemaining,
                YouTubeSubscribers = youTubeSubscribers,
                CommandsUsed = ctx.CommandsUsed,
                MessagesCount = ctx.MessageCount,
                Uptime = uptime,
            };

            return Ok(new StatusResponseDto<DashboardStatsDto> { Data = stats });
        }

        // Channel not currently active in registry — fall back to DB for basic info.
        Result<ChannelDto> result = await _channelService.GetAsync(channelId, ct);
        if (result.IsFailure)
            return ResultResponse(result);

        ChannelDto channel = result.Value;
        DashboardStatsDto fallback = new()
        {
            IsLive = channel.IsLive,
            HasStream = hasStream,
            StreamTitle = twitchTitle ?? channel.Title,
            GameName = twitchGame ?? channel.GameName,
            ViewerCount = channel.ViewerCount ?? 0,
            FollowerCount = followerCount,
            SubscriberCount = subscriberCount,
            ChattersToday = chattersToday,
            SupporterEventsToday = supporterEventsToday,
            SupporterAmountMinorToday = supporterAmountToday,
            SupporterCurrency = supporterCurrency,
            PlatformsLive = platformsLive,
            YouTubeQuotaRemaining = youTubeQuotaRemaining,
            YouTubeSubscribers = youTubeSubscribers,
            CommandsUsed = 0,
            MessagesCount = 0,
            Uptime = null,
        };

        return Ok(new StatusResponseDto<DashboardStatsDto> { Data = fallback });
    }

    /// <summary>
    /// Any metrics of one stream (the latest, live or ended, when <paramref name="streamId"/> is omitted), counted
    /// from recorded data in the stream window. <paramref name="metrics"/> is a comma-separated list of metric keys
    /// (all when omitted); an unknown key is a 400 naming it. Each key fills the property of the same name.
    /// </summary>
    [HttpGet("{channelId}/stream-stats")]
    [RequireAction("dashboard:read")]
    [ProducesResponseType<StatusResponseDto<StreamStatsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStreamStats(
        string channelId,
        [FromQuery] string? streamId,
        [FromQuery] string? metrics,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");

        string[]? keys = metrics?.Split(
            ',',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
        );
        return ResultResponse(await _streamStats.GetAsync(tenantId, streamId, keys, ct));
    }

    /// <summary>The kept recaps (end credits) of the channel's streams, newest stream first, paged.</summary>
    [HttpGet("{channelId}/stream-recaps")]
    [RequireAction("dashboard:read")]
    [ProducesResponseType<PaginatedResponse<StreamRecapDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListStreamRecaps(
        string channelId,
        [FromQuery] PageRequestDto request,
        [FromServices] IStreamRecapService recaps,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");

        PaginationParams pagination = new(request.Page, request.Take);
        Result<PagedList<StreamRecapDto>> result = await recaps.ListAsync(tenantId, pagination, ct);
        if (result.IsFailure)
            return ResultResponse(result);

        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>The kept recap of one stream.</summary>
    [HttpGet("{channelId}/stream-recaps/{streamId}")]
    [RequireAction("dashboard:read")]
    [ProducesResponseType<StatusResponseDto<StreamRecapDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStreamRecap(
        string channelId,
        string streamId,
        [FromServices] IStreamRecapService recaps,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");

        return ResultResponse(await recaps.GetAsync(tenantId, streamId, ct));
    }

    /// <summary>
    /// Builds (or rebuilds) and keeps the recap of a past stream from the recorded data, through the same service
    /// the live raid recap uses. Owner/admin only.
    /// </summary>
    [HttpPost("{channelId}/stream-recaps/{streamId}")]
    [RequireAction("dashboard:recap:build")]
    [ProducesResponseType<StatusResponseDto<StreamRecapDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> BuildStreamRecap(
        string channelId,
        string streamId,
        [FromServices] IStreamRecapService recaps,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");

        return ResultResponse(await recaps.BuildAsync(tenantId, streamId, null, ct));
    }

    private const int MaxActivityStreams = 3;
    private const int StreamActivityCap = 1000;

    /// <summary>
    /// Returns recent channel activity events, or every event of the newest <c>streams</c> streams.
    /// </summary>
    [HttpGet("{channelId}/activity")]
    [RequireAction("dashboard:read")]
    [ProducesResponseType<StatusResponseDto<List<ActivityEventDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetActivity(
        string channelId,
        [FromQuery] string? types,
        [FromQuery] int? streams,
        [FromQuery] int? take,
        [FromQuery] int? page,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");

        // A page that wants only some kinds (Supporters: subs, gifts, cheers) names them in `types` and gets a
        // deeper window of just those; a caller that names no `streams` keeps the newest-20 behavior.
        List<string>? wantedTypes = ParseActivityTypes(types);
        int windowSize = wantedTypes is null ? 40 : 200;
        int feedSize = wantedTypes is null ? 20 : 100;

        // `streams` asks for every event of the newest N streams (the home panel: 1, the Events page: 2), bounded
        // by those streams instead of a row count; the cap only guards a runaway journal.
        DateTime? since = null;
        if (streams is > 0)
        {
            since = StreamWindowStart(
                _db.Streams,
                tenantId,
                Math.Min(streams.Value, MaxActivityStreams)
            );
            windowSize = StreamActivityCap + 200;
            feedSize = StreamActivityCap;
        }

        // The client chooses its own page: `take` rows from page `page` (1-based), whatever the defaults above say.
        // The window grows with the page, with slack for the duplicate follows collapsed below.
        int skip = 0;
        if (take is > 0 || page is > 0)
        {
            feedSize = Math.Clamp(take ?? feedSize, 1, ListPaginationFilter.MaxTake);
            skip = (Math.Max(page ?? 1, 1) - 1) * feedSize;
            windowSize = skip + feedSize + 200;
        }

        // Chat messages (channel.chat.message) are excluded — they live in the Chat page.
        // Activity shows stream milestones only: follows, subs, raids, cheers, redemptions, etc.
        // Pull a few extra rows so that after collapsing duplicate follows below the feed still fills ~20.
        List<ChannelEvent> recent = await RecentActivityWindow(
                _db.ChannelEvents,
                tenantId,
                wantedTypes,
                windowSize,
                since
            )
            .ToListAsync(ct);

        List<ChannelEvent> events = [.. CollapseRepeatFollows(recent, skip + feedSize).Skip(skip)];

        List<Guid> userIds =
        [
            .. events.Where(e => e.UserId is not null).Select(e => e.UserId!.Value).Distinct(),
        ];

        Dictionary<Guid, User> users = await _db
            .Users.Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, ct);

        // A gift or sub recipient is named only in the payload; fetch their user rows (by Twitch id) so the feed
        // can hand the Supporters page the recipient's own chat color.
        List<string> recipientIds =
        [
            .. events
                .Select(e => FirstTextField(e.Data, RecipientTwitchIdFields))
                .OfType<string>()
                .Distinct(),
        ];

        Dictionary<string, User> recipientsByTwitchId = (recipientIds.Count == 0) switch
        {
            true => [],
            false => await _db
                .Users.Where(u => u.TwitchUserId != null && recipientIds.Contains(u.TwitchUserId))
                .ToDictionaryAsync(u => u.TwitchUserId!, ct),
        };

        List<ActivityEventDto> result =
        [
            .. events.Select(e =>
            {
                // An untagged event is a Twitch one: only Twitch sends raids and redemptions.
                string platform = ResolvePlatformFromData(e.Data) ?? AuthEnums.Platform.Twitch;
                bool onTwitch = platform == AuthEnums.Platform.Twitch;

                // Elsewhere the payload alone names the person: an older row can link a Kick id to the
                // Twitch viewer with that number.
                User? actor = null;
                if (onTwitch && e.UserId is not null)
                    users.TryGetValue(e.UserId.Value, out actor);

                string? username = actor?.DisplayName;

                // Most events carry no local User row (a follower or raider who never chatted), so the name only
                // ever lived in the event payload — resolving it from there is what turns a wall of "— followed"
                // back into real names.
                username ??= ResolveActorNameFromData(e.Data);

                // Normalize legacy event types imported from the previous bot to their canonical
                // EventSub equivalents so the frontend only needs one switch on the modern names.
                string normalizedType = e.Type switch
                {
                    "raid" => "channel.raid",
                    "follow" => "channel.follow",
                    "subscribe" => "channel.subscribe",
                    "cheer" => "channel.cheer",
                    _ => e.Type,
                };

                return new ActivityEventDto(
                    e.Id,
                    normalizedType,
                    e.UserId?.ToString(),
                    username,
                    e.Data,
                    e.CreatedAt,
                    actor?.TwitchUserId ?? ResolveActorTwitchIdFromData(e.Data),
                    onTwitch ? ResolveActivityColor(e.Data, actor, recipientsByTwitchId) : null,
                    // A replay finds its stored event and captured alert by a Guid row id; supporter rows and
                    // shoutout attempts have other ids, so nothing of theirs is kept.
                    CanReplay: Guid.TryParse(e.Id, out _),
                    Platform: platform
                );
            }),
        ];

        return Ok(new StatusResponseDto<List<ActivityEventDto>> { Data = result });
    }

    /// <summary>
    /// Replays one past activity-feed event the way viewers experienced it — the bot's chat reply, the TTS and
    /// the overlay alerts; a gift bomb replays its whole chain (the gifter's line, then each recipient's) in the
    /// original order. Presentation-only: it NEVER re-runs currency grants, loyalty points, reward fulfilment,
    /// counters, stats or hype-train state, and never writes an activity or journal row
    /// (<see cref="IActivityReplayService"/>).
    /// </summary>
    [HttpPost("{channelId}/activity/{eventId}/replay")]
    [RequireAction("dashboard:replay")]
    [EnableRateLimiting(RateLimitPolicyNames.WriteExpensive)]
    [ProducesResponseType<StatusResponseDto<ReplayActivityResultDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ReplayActivity(
        string channelId,
        string eventId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid tenantId))
            return BadRequestResponse("Invalid channel id.");

        Result<ActivityReplayResult> replay = await _activityReplay.ReplayAsync(
            tenantId,
            eventId,
            ct
        );

        return ResultResponse(
            replay.Map(r => new ReplayActivityResultDto(
                r.EventsReplayed,
                r.ChatMessagesSent,
                r.TtsQueued,
                r.OverlaysShown,
                r.WidgetsNotified,
                r.StepsSkipped
            ))
        );
    }

    // The actor's name is carried in the event payload — modern EventSub events store it under
    // actorDisplay/actorLogin (raids also fromDisplayName/fromLogin), legacy imported events under user/user.name.
    // Display-name fields are tried before login fields so the feed shows "R2_ADHD2", not "r2_adhd2".
    private static readonly string[] ActorNameFields =
    [
        "actorDisplay",
        "userDisplayName",
        "fromDisplayName",
        "user",
        "actorLogin",
        "userLogin",
        "fromLogin",
        "user.name",
    ];

    // Where the actor's Twitch user id lives: the projection's field first, then the raw EventSub and legacy ones.
    private static readonly string[] ActorTwitchIdFields =
    [
        "actorTwitchUserId",
        "userId",
        "fromUserId",
        "user.id",
    ];

    /// <summary>
    /// A day's supporter money as ONE honest number: the minor-unit total + its currency when every
    /// amount-bearing event shares a single currency; (null, null) for an amount-less or mixed-currency day —
    /// never a meaningless cross-currency sum.
    /// </summary>
    internal static (long? AmountMinor, string? Currency) AggregateSupporterAmounts(
        IReadOnlyList<(long? Amount, string? Currency)> events
    )
    {
        List<string> currencies =
        [
            .. events
                .Where(e => e.Amount is not null && e.Currency is not null)
                .Select(e => e.Currency!)
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
        if (currencies.Count != 1)
            return (null, null); // no amounts at all, or a mixed-currency day.

        long total = events.Where(e => e.Amount is not null).Sum(e => e.Amount!.Value);
        return (total, currencies[0]);
    }

    /// <summary>
    /// The platforms the channel's OWNER is live on right now, aggregated across every platform presence
    /// channel they own (the primary Twitch row plus the provisioned YouTube/Kick tenant rows, whose
    /// <c>IsLive</c> the respective live trackers stamp). Only the owner's own channels count — another
    /// streamer's live state never leaks in. Sorted alphabetically for a stable wire order.
    /// </summary>
    /// <summary>The YouTube quota units left today, or null for a channel with no YouTube connection.</summary>
    internal static async Task<int?> ResolveYouTubeQuotaAsync(
        IApplicationDbContext db,
        IYouTubeQuotaBudget budget,
        Guid tenantId,
        CancellationToken ct
    )
    {
        bool connected = await db.IntegrationConnections.AnyAsync(
            c =>
                c.BroadcasterId == tenantId
                && c.Provider == AuthEnums.IntegrationProvider.YouTube
                && c.Status != AuthEnums.IntegrationStatus.Revoked,
            ct
        );

        return connected switch
        {
            true => budget.RemainingUnits,
            false => null,
        };
    }

    /// <summary>The YouTube subscriber count, or null when YouTube is not connected or gives no number.</summary>
    internal static async Task<int?> ResolveYouTubeSubscribersAsync(
        IYouTubeChannelStatsService stats,
        Guid tenantId,
        CancellationToken ct
    )
    {
        Result<int> result = await stats.GetSubscriberCountAsync(tenantId, ct);

        return result.IsSuccess switch
        {
            true => result.Value,
            false => null,
        };
    }

    internal static async Task<List<string>> ResolvePlatformsLiveAsync(
        IApplicationDbContext db,
        Guid tenantId,
        CancellationToken ct
    )
    {
        Guid ownerUserId = await db
            .Channels.Where(c => c.Id == tenantId)
            .Select(c => c.OwnerUserId)
            .FirstOrDefaultAsync(ct);
        if (ownerUserId == Guid.Empty)
            return [];

        return await db
            .Channels.Where(c => c.OwnerUserId == ownerUserId && c.IsLive)
            .Select(c => c.Provider)
            .Distinct()
            .OrderBy(p => p)
            .ToListAsync(ct);
    }

    /// <summary>
    /// The newest non-chat events of a channel, newest first. A <paramref name="types"/> filter narrows the window to
    /// those event types before the cut, so a busy stretch of redemptions cannot push a sub or gift out of a page
    /// that only wants subs and gifts.
    /// </summary>
    internal static IQueryable<ChannelEvent> RecentActivityWindow(
        IQueryable<ChannelEvent> source,
        Guid tenantId,
        IReadOnlyCollection<string>? types,
        int take,
        DateTime? since = null
    )
    {
        IQueryable<ChannelEvent> channelRows = source.Where(e =>
            e.ChannelId == tenantId && e.Type != "channel.chat.message"
        );
        if (since is { } windowStart)
            channelRows = channelRows.Where(e => e.CreatedAt >= windowStart);
        if (types is { Count: > 0 })
        {
            // Legacy imported rows carry the short names the feed normalizes; keep them in the window.
            List<string> wanted =
            [
                .. types,
                .. LegacyActivityTypes.Where(p => types.Contains(p.Value)).Select(p => p.Key),
            ];
            channelRows = channelRows.Where(e => wanted.Contains(e.Type));
        }

        return channelRows.OrderByDescending(e => e.CreatedAt).Take(take);
    }

    /// <summary>
    /// The first <paramref name="limit"/> rows of a newest-first feed, with one follow per viewer. A viewer is either
    /// following or not, so a second follow row is an EventSub redelivery. Other types can repeat and are all kept.
    /// </summary>
    internal static List<ChannelEvent> CollapseRepeatFollows(
        IEnumerable<ChannelEvent> newestFirst,
        int limit
    )
    {
        HashSet<string> seenFollowers = [];
        List<ChannelEvent> events = [];
        foreach (ChannelEvent e in newestFirst)
        {
            if (e.Type is "channel.follow" or "follow" && !IsFirstFollow(e, seenFollowers))
                continue;

            events.Add(e);
            if (events.Count >= limit)
                break;
        }

        return events;
    }

    // A viewer with no local user row is known only by the id in the payload, so both ids are remembered.
    private static bool IsFirstFollow(ChannelEvent follow, HashSet<string> seenFollowers)
    {
        string?[] ids = [follow.UserId?.ToString(), ResolveActorTwitchIdFromData(follow.Data)];
        List<string> known = [.. ids.OfType<string>()];
        bool repeat = known.Any(seenFollowers.Contains);
        seenFollowers.UnionWith(known);
        return !repeat;
    }

    /// <summary>
    /// When the window of the newest <paramref name="streams"/> streams opens: the start of the Nth newest stream
    /// that recorded a start. Fewer streams than asked open it at the oldest one; no stream gives null.
    /// </summary>
    internal static DateTime? StreamWindowStart(
        IQueryable<NomNomzBot.Domain.Stream.Entities.Stream> source,
        Guid tenantId,
        int streams
    )
    {
        List<DateTimeOffset?> starts = source
            .Where(s => s.ChannelId == tenantId && s.StartedAt != null)
            .OrderByDescending(s => s.StartedAt)
            .Take(streams)
            .Select(s => s.StartedAt)
            .ToList();

        return starts.Count == 0 ? null : starts[^1]!.Value.UtcDateTime;
    }

    private static readonly Dictionary<string, string> LegacyActivityTypes = new()
    {
        ["raid"] = "channel.raid",
        ["follow"] = "channel.follow",
        ["subscribe"] = "channel.subscribe",
        ["cheer"] = "channel.cheer",
    };

    /// <summary>Splits the comma-separated <c>types</c> query; blank means no filter.</summary>
    internal static List<string>? ParseActivityTypes(string? raw)
    {
        List<string> types =
        [
            .. (raw ?? "").Split(
                ',',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
            ),
        ];
        return types.Count == 0 ? null : types;
    }

    /// <summary>
    /// Extracts the actor's display name (falling back to login) from a channel event's JSON payload, so an event
    /// whose actor has no local <see cref="User"/> row still resolves a name. Returns null for a missing/blank
    /// payload, a non-object payload, or one with none of the known name fields.
    /// </summary>
    internal static string? ResolveActorNameFromData(string? data) =>
        FirstTextField(data, ActorNameFields);

    /// <summary>
    /// Extracts the actor's Twitch user id from a channel event's JSON payload, so an actor with no local
    /// <see cref="User"/> row still opens a profile. Null when no known id field holds text.
    /// </summary>
    internal static string? ResolveActorTwitchIdFromData(string? data) =>
        FirstTextField(data, ActorTwitchIdFields);

    private static readonly string[] PlatformFields = ["provider"];

    internal static string? ResolvePlatformFromData(string? data) =>
        FirstTextField(data, PlatformFields);

    private static readonly string[] RecipientTwitchIdFields = ["recipientUserId"];

    /// <summary>
    /// The chat color of the person the event is about. A gift or sub recipient is named only in the payload
    /// (<c>recipientUserId</c>), so the recipient's own user supplies the color; a recipient with no local row has
    /// no color rather than borrowing the gifter's. Events without a recipient use the actor's color.
    /// </summary>
    internal static string? ResolveActivityColor(
        string? data,
        User? actor,
        IReadOnlyDictionary<string, User> usersByTwitchId
    )
    {
        string? recipientId = FirstTextField(data, RecipientTwitchIdFields);
        if (recipientId is null)
            return actor?.Color;

        return usersByTwitchId.TryGetValue(recipientId, out User? recipient) switch
        {
            true => recipient.Color,
            false => null,
        };
    }

    private static string? FirstTextField(string? data, string[] fields)
    {
        if (string.IsNullOrWhiteSpace(data))
            return null;

        try
        {
            using JsonDocument document = JsonDocument.Parse(data);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return null;

            foreach (string field in fields)
                if (
                    document.RootElement.TryGetProperty(field, out JsonElement value)
                    && value.ValueKind == JsonValueKind.String
                )
                {
                    string? name = value.GetString();
                    if (!string.IsNullOrWhiteSpace(name))
                        return name;
                }

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
