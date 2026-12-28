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

using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Analytics;
using NomNomzBot.Domain.Analytics.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Dashboard.Stats;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Services.Analytics;

/// <summary>
/// Per-channel analytics reads (analytics.md §3.3) over the projected M.8 / M.7 roll-ups, plus the
/// per-stream views ("stream by stream, not all-time") window-folded from the raw activity tables.
/// </summary>
public sealed class ChannelAnalyticsService(IApplicationDbContext db, TimeProvider clock)
    : IChannelAnalyticsService
{
    private const int MaxRangeDays = 366;

    public async Task<Result<IReadOnlyList<ChannelAnalyticsDailyDto>>> GetDailySeriesAsync(
        Guid broadcasterId,
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default
    )
    {
        if (!IsValidRange(from, to))
            return Result.Failure<IReadOnlyList<ChannelAnalyticsDailyDto>>(
                "from must be on or before to and the range must not exceed 366 days.",
                "VALIDATION_FAILED"
            );

        List<ChannelAnalyticsDailyDto> series = await db
            .ChannelAnalyticsDailies.Where(r =>
                r.BroadcasterId == broadcasterId && r.ActivityDate >= from && r.ActivityDate <= to
            )
            .OrderBy(r => r.ActivityDate)
            .Select(r => new ChannelAnalyticsDailyDto(
                r.ActivityDate,
                r.UniqueChatters,
                r.TotalMessages,
                r.TotalWatchSeconds,
                r.NewFollowers,
                r.NewSubscribers,
                r.BitsCheered,
                r.CommandsRun,
                r.RedemptionsCount,
                r.SongRequests,
                r.CurrencyEarnedTotal,
                r.CurrencySpentTotal,
                r.GamesPlayed,
                r.PeakViewers
            ))
            .ToListAsync(ct);

        return Result.Success<IReadOnlyList<ChannelAnalyticsDailyDto>>(series);
    }

    public async Task<Result<ChannelAnalyticsSummaryDto>> GetSummaryAsync(
        Guid broadcasterId,
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default
    )
    {
        if (!IsValidRange(from, to))
            return Result.Failure<ChannelAnalyticsSummaryDto>(
                "from must be on or before to and the range must not exceed 366 days.",
                "VALIDATION_FAILED"
            );

        List<ChannelAnalyticsDaily> current = await RangeRowsAsync(broadcasterId, from, to, ct);

        int spanDays = to.DayNumber - from.DayNumber + 1;
        DateOnly prevTo = from.AddDays(-1);
        DateOnly prevFrom = prevTo.AddDays(-(spanDays - 1));
        List<ChannelAnalyticsDaily> previous = await RangeRowsAsync(
            broadcasterId,
            prevFrom,
            prevTo,
            ct
        );

        ChannelAnalyticsDeltasDto deltas = new(
            Pct(current.Sum(r => r.TotalMessages), previous.Sum(r => r.TotalMessages)),
            Pct(current.Sum(r => (long)r.NewFollowers), previous.Sum(r => (long)r.NewFollowers)),
            Pct(
                current.Sum(r => (long)r.NewSubscribers),
                previous.Sum(r => (long)r.NewSubscribers)
            ),
            Pct(current.Sum(r => r.BitsCheered), previous.Sum(r => r.BitsCheered)),
            Pct(current.Sum(r => r.CommandsRun), previous.Sum(r => r.CommandsRun)),
            Pct(current.Sum(r => r.RedemptionsCount), previous.Sum(r => r.RedemptionsCount))
        );

        ChannelAnalyticsSummaryDto summary = new(
            from,
            to,
            current.Sum(r => r.TotalMessages),
            current.Sum(r => r.NewFollowers),
            current.Sum(r => r.NewSubscribers),
            current.Sum(r => r.BitsCheered),
            current.Sum(r => r.CommandsRun),
            current.Sum(r => r.RedemptionsCount),
            current.Sum(r => r.SongRequests),
            current.Sum(r => r.CurrencyEarnedTotal),
            current.Sum(r => r.CurrencySpentTotal),
            current.Count == 0 ? null : current.Max(r => r.PeakViewers),
            deltas
        );
        return Result.Success(summary);
    }

    public async Task<Result<IReadOnlyList<TopViewerDto>>> GetTopViewersAsync(
        Guid broadcasterId,
        TopViewerMetric metric,
        DateOnly from,
        DateOnly to,
        int top,
        CancellationToken ct = default
    )
    {
        if (!IsValidRange(from, to) || top is < 1 or > 1000)
            return Result.Failure<IReadOnlyList<TopViewerDto>>(
                "Invalid range or top out of [1, 1000].",
                "VALIDATION_FAILED"
            );

        List<ViewerEngagementDaily> rows = await db
            .ViewerEngagementDailies.Where(e =>
                e.BroadcasterId == broadcasterId && e.ActivityDate >= from && e.ActivityDate <= to
            )
            .ToListAsync(ct);

        // Deduplicate before building the dictionary — a viewer can have >1 profile row when
        // the projection replayed after a schema migration (idempotency guard missed the upsert).
        Dictionary<Guid, ViewerProfile> profileByUser = (
            await db.ViewerProfiles.Where(p => p.BroadcasterId == broadcasterId).ToListAsync(ct)
        )
            .GroupBy(p => p.ViewerUserId)
            .ToDictionary(g => g.Key, g => g.First());

        List<TopViewerDto> ranked =
        [
            .. rows.Where(e =>
                    !(
                        profileByUser.TryGetValue(e.ViewerUserId, out ViewerProfile? p)
                        && p.IsAnalyticsOptedOut
                    )
                )
                .GroupBy(e => e.ViewerUserId)
                .Select(g => new TopViewerDto(
                    g.Key,
                    profileByUser.TryGetValue(g.Key, out ViewerProfile? p) switch
                    {
                        true => p.DisplayNameSnapshot,
                        false => null,
                    },
                    g.Sum(e => MetricValue(e, metric))
                ))
                .OrderByDescending(d => d.MetricValue)
                .Take(top),
        ];
        Dictionary<Guid, string> names = await db.DisplayNamesAsync(
            ranked
                .Where(viewer => string.IsNullOrWhiteSpace(viewer.DisplayName))
                .Select(viewer => (Guid?)viewer.ViewerUserId),
            ct
        );
        return Result.Success<IReadOnlyList<TopViewerDto>>([
            .. ranked.Select(viewer =>
                viewer with
                {
                    DisplayName =
                        names.GetValueOrDefault(viewer.ViewerUserId) ?? viewer.DisplayName,
                }
            ),
        ]);
    }

    public async Task<Result<PagedList<StreamListItemDto>>> ListStreamsAsync(
        Guid broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        IQueryable<Domain.Stream.Entities.Stream> query = db
            .Streams.Where(s => s.ChannelId == broadcasterId && s.StartedAt != null)
            .OrderByDescending(s => s.StartedAt);

        int total = await query.CountAsync(ct);
        List<Domain.Stream.Entities.Stream> page = await query
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);

        List<StreamWindow> windows = [.. page.Select(ToWindow)];
        Dictionary<string, StreamChatCounts> chat = await StreamActivityCounts.ChatByStreamAsync(
            db,
            broadcasterId,
            windows,
            ct
        );
        Dictionary<string, int> follows = await StreamActivityCounts.FollowsByStreamAsync(
            db,
            broadcasterId,
            windows,
            ct
        );
        Dictionary<string, List<string>> switches =
            await StreamActivityCounts.CategorySwitchesByStreamAsync(
                db,
                broadcasterId,
                windows,
                ct
            );

        List<StreamListItemDto> items =
        [
            .. page.Select(s =>
            {
                StreamChatCounts counts = chat.GetValueOrDefault(s.Id);
                List<string> categories =
                [
                    .. switches.GetValueOrDefault(s.Id) ?? [],
                    .. string.IsNullOrWhiteSpace(s.GameName) ? [] : new[] { s.GameName },
                ];
                return new StreamListItemDto(
                    s.Id,
                    s.Title,
                    s.GameName,
                    s.StartedAt,
                    s.EndedAt,
                    DurationSeconds(s),
                    s.PeakViewers,
                    counts.TotalMessages,
                    counts.UniqueChatters,
                    follows.GetValueOrDefault(s.Id),
                    [.. categories.Distinct(StringComparer.Ordinal)]
                );
            }),
        ];

        return Result.Success(
            new PagedList<StreamListItemDto>(items, pagination.Page, pagination.PageSize, total)
        );
    }

    public async Task<Result<StreamAnalyticsDto>> GetStreamAsync(
        Guid broadcasterId,
        string streamId,
        CancellationToken ct = default
    )
    {
        Domain.Stream.Entities.Stream? stream = await db.Streams.FirstOrDefaultAsync(
            s => s.ChannelId == broadcasterId && s.Id == streamId,
            ct
        );
        if (stream is null || stream.StartedAt is null)
            return Errors.NotFound<StreamAnalyticsDto>("Stream", streamId);

        StreamWindow window = ToWindow(stream);
        DateTime windowStart = window.Start;
        DateTime windowEnd = window.End;

        StreamChatCounts chatCounts = (
            await StreamActivityCounts.ChatByStreamAsync(db, broadcasterId, [window], ct)
        ).GetValueOrDefault(stream.Id);
        long totalMessages = chatCounts.TotalMessages;
        int uniqueChatters = chatCounts.UniqueChatters;

        // The activity-feed rows the alert handlers + projection log — counted by their canonical keys.
        Dictionary<string, int> eventCounts = await db
            .ChannelEvents.Where(e =>
                e.ChannelId == broadcasterId
                && e.CreatedAt >= windowStart
                && e.CreatedAt < windowEnd
            )
            .GroupBy(e => e.Type)
            .Select(g => new { Type = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Type, g => g.Count, ct);

        int newSubscribers = await PaidNewSubscribersAsync(broadcasterId, window, ct);

        long commandsRun = await db.CommandUsages.LongCountAsync(
            u =>
                u.BroadcasterId == broadcasterId
                && u.WasSuccessful
                && u.CreatedAt >= windowStart
                && u.CreatedAt < windowEnd,
            ct
        );

        // The full-transcript ask (owner, 2026-09-14): the voice-listener page's spoken-word transcript for
        // THIS stream, chronological — read regardless of whether the stream is still live so the page shows
        // whatever has been captured so far.
        List<Domain.Commands.Entities.VoiceTranscriptSegment> transcriptRows = await db
            .VoiceTranscriptSegments.Where(s =>
                s.BroadcasterId == broadcasterId && s.StreamId == stream.Id
            )
            .OrderBy(s => s.SpokenAt)
            .ToListAsync(ct);
        List<VoiceTranscriptSegmentDto> transcript =
        [
            .. transcriptRows.Select(s => new VoiceTranscriptSegmentDto(
                s.Text,
                new DateTimeOffset(s.SpokenAt, TimeSpan.Zero)
            )),
        ];

        StreamAnalyticsDto dto = new(
            stream.Id,
            stream.Title,
            stream.GameName,
            stream.StartedAt,
            stream.EndedAt,
            DurationSeconds(stream),
            stream.PeakViewers,
            totalMessages,
            uniqueChatters,
            eventCounts.GetValueOrDefault(StreamActivityCounts.FollowEventType),
            newSubscribers,
            eventCounts.GetValueOrDefault("channel.cheer"),
            commandsRun,
            eventCounts.GetValueOrDefault("channel.channel_points_custom_reward_redemption.add"),
            transcript
        );
        return Result.Success(dto);
    }

    // The channel-event-log types whose Data JSON carries the per-event "provider" tag (added by
    // TwitchChannelEventLogProjection) and that feed the current channel/summary headline metrics.
    private static readonly IReadOnlyDictionary<string, PlatformEventKind> PlatformEventTypes =
        new Dictionary<string, PlatformEventKind>(StringComparer.Ordinal)
        {
            ["channel.follow"] = PlatformEventKind.Follow,
            ["channel.subscribe"] = PlatformEventKind.Subscribe,
            ["channel.subscription.message"] = PlatformEventKind.Subscribe,
            ["channel.subscription.gift"] = PlatformEventKind.Subscribe,
            ["channel.cheer"] = PlatformEventKind.Cheer,
        };

    private enum PlatformEventKind
    {
        Follow,
        Subscribe,
        Cheer,
    }

    public async Task<
        Result<IReadOnlyList<ChannelAnalyticsPlatformSummaryDto>>
    > GetPlatformSummaryAsync(
        Guid broadcasterId,
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default
    )
    {
        if (!IsValidRange(from, to))
            return Result.Failure<IReadOnlyList<ChannelAnalyticsPlatformSummaryDto>>(
                "from must be on or before to and the range must not exceed 366 days.",
                "VALIDATION_FAILED"
            );

        DateTime windowStart = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        DateTime windowEnd = to.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);

        // Messages + unique chatters: ChatMessage.Provider is a real, first-class column populated by
        // every chat ingest path (Twitch EventSub, Kick webhook, YouTube poller) — no JSON parsing needed.
        List<(string Provider, string UserId)> chatRows = await db
            .ChatMessages.WrittenByPeople()
            .Where(m =>
                m.BroadcasterId == broadcasterId
                && m.CreatedAt >= windowStart
                && m.CreatedAt <= windowEnd
            )
            .Select(m => new ValueTuple<string, string>(m.Provider, m.UserId))
            .ToListAsync(ct);

        Dictionary<string, (long Messages, int UniqueChatters)> chatByProvider = chatRows
            .GroupBy(r => r.Provider, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => ((long)g.Count(), g.Select(r => r.UserId).Distinct().Count()),
                StringComparer.Ordinal
            );

        // Follows/subs/cheers have no dedicated persisted column for their provider — fold it out of the
        // channel-event-log's Data JSON snapshot instead (populated by TwitchChannelEventLogProjection).
        List<string> eventTypes = [.. PlatformEventTypes.Keys];
        List<(string Type, string? Data)> eventRows = await db
            .ChannelEvents.Where(e =>
                e.ChannelId == broadcasterId
                && e.CreatedAt >= windowStart
                && e.CreatedAt <= windowEnd
                && eventTypes.Contains(e.Type)
            )
            .Select(e => new ValueTuple<string, string?>(e.Type, e.Data))
            .ToListAsync(ct);

        Dictionary<string, (int Follows, int Subscribes, long Bits)> factsByProvider = new(
            StringComparer.Ordinal
        );
        foreach ((string type, string? data) in eventRows)
        {
            if (!PlatformEventTypes.TryGetValue(type, out PlatformEventKind kind))
                continue;
            string provider = ExtractProvider(data);
            (int Follows, int Subscribes, long Bits) current = factsByProvider.GetValueOrDefault(
                provider,
                (0, 0, 0)
            );
            factsByProvider[provider] = kind switch
            {
                PlatformEventKind.Follow => (current.Follows + 1, current.Subscribes, current.Bits),
                PlatformEventKind.Subscribe => (
                    current.Follows,
                    current.Subscribes + 1,
                    current.Bits
                ),
                // Kicks and Super Chats are stored as a cheer too, but they are not bits.
                PlatformEventKind.Cheer when provider == AuthEnums.Platform.Twitch => (
                    current.Follows,
                    current.Subscribes,
                    current.Bits + ExtractBits(data)
                ),
                _ => current,
            };
        }

        IEnumerable<string> providers = chatByProvider.Keys.Union(
            factsByProvider.Keys,
            StringComparer.Ordinal
        );

        List<ChannelAnalyticsPlatformSummaryDto> breakdown =
        [
            .. providers
                .Select(provider =>
                {
                    (long Messages, int UniqueChatters) chat = chatByProvider.GetValueOrDefault(
                        provider,
                        (0, 0)
                    );
                    (int Follows, int Subscribes, long Bits) facts =
                        factsByProvider.GetValueOrDefault(provider, (0, 0, 0));
                    return new ChannelAnalyticsPlatformSummaryDto(
                        provider,
                        chat.Messages,
                        chat.UniqueChatters,
                        facts.Follows,
                        facts.Subscribes,
                        facts.Bits
                    );
                })
                .OrderByDescending(d => d.TotalMessages + d.NewFollowers + d.NewSubscribers),
        ];

        return Result.Success<IReadOnlyList<ChannelAnalyticsPlatformSummaryDto>>(breakdown);
    }

    public async Task<Result<ChannelChatHoursDto>> GetChatHoursAsync(
        Guid broadcasterId,
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default
    )
    {
        if (!IsValidRange(from, to))
            return Result.Failure<ChannelChatHoursDto>(
                "from must be on or before to and the range must not exceed 366 days.",
                "VALIDATION_FAILED"
            );

        TimeZoneInfo zone = await ChannelZoneAsync(broadcasterId, ct);

        // The range is local dates in the channel zone: local midnight of `from` up to local midnight after `to`.
        DateTime windowStart = LocalMidnightToUtc(from, zone);
        DateTime windowEnd = LocalMidnightToUtc(to.AddDays(1), zone);

        // Set-based in SQL: count per (UTC quarter hour, chatter). Quarter hours keep every real-world zone
        // offset (whole, half and 45-minute) exact, and the per-chatter rows let the in-memory shift union
        // distinct chatters when quarter hours of one local hour merge. The zone shift runs in memory
        // because SQL time-zone conversion is not available on both Postgres and SQLite.
        var quarters = await db
            .ChatMessages.WrittenByPeople()
            .Where(m =>
                m.BroadcasterId == broadcasterId
                && m.CreatedAt >= windowStart
                && m.CreatedAt < windowEnd
            )
            .GroupBy(m => new
            {
                m.CreatedAt.Year,
                m.CreatedAt.Month,
                m.CreatedAt.Day,
                m.CreatedAt.Hour,
                Quarter = m.CreatedAt.Minute / 15,
                m.UserId,
            })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                g.Key.Day,
                g.Key.Hour,
                g.Key.Quarter,
                g.Key.UserId,
                Messages = g.Count(),
            })
            .ToListAsync(ct);

        Dictionary<(int Day, int Hour), (long Messages, HashSet<string> Chatters)> cells = [];
        foreach (var row in quarters)
        {
            DateTime utc = new(
                row.Year,
                row.Month,
                row.Day,
                row.Hour,
                row.Quarter * 15,
                0,
                DateTimeKind.Utc
            );
            DateTime local = TimeZoneInfo.ConvertTimeFromUtc(utc, zone);
            (int Day, int Hour) key = ((int)local.DayOfWeek, local.Hour);
            (long Messages, HashSet<string> Chatters) cell = cells.GetValueOrDefault(
                key,
                (0, new HashSet<string>(StringComparer.Ordinal))
            );
            cell.Chatters.Add(row.UserId);
            cells[key] = (cell.Messages + row.Messages, cell.Chatters);
        }

        List<ChatHourCellDto> result =
        [
            .. cells
                .OrderBy(c => c.Key.Day)
                .ThenBy(c => c.Key.Hour)
                .Select(c => new ChatHourCellDto(
                    c.Key.Day,
                    c.Key.Hour,
                    c.Value.Messages,
                    c.Value.Chatters.Count
                )),
        ];
        return Result.Success(new ChannelChatHoursDto(zone.Id, result));
    }

    public async Task<Result<IReadOnlyList<ChannelMonthlyChattersDto>>> GetMonthlyChattersAsync(
        Guid broadcasterId,
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default
    )
    {
        if (!IsValidRange(from, to))
            return Result.Failure<IReadOnlyList<ChannelMonthlyChattersDto>>(
                "from must be on or before to and the range must not exceed 366 days.",
                "VALIDATION_FAILED"
            );

        var months = await db
            .ChannelChatterDays.Where(day =>
                day.BroadcasterId == broadcasterId
                && day.ActivityDate >= from
                && day.ActivityDate <= to
                && day.Chatted
            )
            .GroupBy(day => new { day.ActivityDate.Year, day.ActivityDate.Month })
            .Select(month => new
            {
                month.Key.Year,
                month.Key.Month,
                UniqueChatters = month.Select(day => day.ChatterHash).Distinct().Count(),
            })
            .ToListAsync(ct);

        List<ChannelMonthlyChattersDto> result =
        [
            .. months
                .OrderBy(month => month.Year)
                .ThenBy(month => month.Month)
                .Select(month => new ChannelMonthlyChattersDto(
                    new(month.Year, month.Month, 1),
                    month.UniqueChatters
                )),
        ];
        return Result.Success<IReadOnlyList<ChannelMonthlyChattersDto>>(result);
    }

    public async Task<Result<IReadOnlyList<TopCommandDto>>> GetTopCommandsAsync(
        Guid broadcasterId,
        DateOnly from,
        DateOnly to,
        int top,
        CancellationToken ct = default
    )
    {
        if (!IsValidRange(from, to) || top is < 1 or > 1000)
            return Result.Failure<IReadOnlyList<TopCommandDto>>(
                "Invalid range or top out of [1, 1000].",
                "VALIDATION_FAILED"
            );

        TimeZoneInfo zone = await ChannelZoneAsync(broadcasterId, ct);
        DateTime windowStart = LocalMidnightToUtc(from, zone);
        DateTime windowEnd = LocalMidnightToUtc(to.AddDays(1), zone);

        // What viewers type: the streamer's own runs are left out.
        Guid? ownerId = await db
            .Channels.Where(c => c.Id == broadcasterId)
            .Select(c => (Guid?)c.OwnerUserId)
            .FirstOrDefaultAsync(ct);

        var rows = await db
            .CommandUsages.Where(u =>
                u.BroadcasterId == broadcasterId
                && u.ViewerUserId != ownerId
                && u.CreatedAt >= windowStart
                && u.CreatedAt < windowEnd
            )
            .GroupBy(u => u.CommandNameSnapshot)
            .Select(g => new
            {
                Name = g.Key,
                Uses = g.LongCount(u => u.WasSuccessful),
                Users = g.Select(u => u.ViewerUserId).Distinct().Count(),
                Failed = g.LongCount(u => !u.WasSuccessful),
            })
            .OrderByDescending(c => c.Uses)
            .ThenBy(c => c.Name)
            .Take(top)
            .ToListAsync(ct);

        List<TopCommandDto> ranked =
        [
            .. rows.Select(r => new TopCommandDto(r.Name, r.Uses, r.Users, r.Failed)),
        ];
        return Result.Success<IReadOnlyList<TopCommandDto>>(ranked);
    }

    private async Task<TimeZoneInfo> ChannelZoneAsync(Guid broadcasterId, CancellationToken ct)
    {
        string? savedZone = await db
            .Channels.Where(c => c.Id == broadcasterId)
            .Select(c => c.User.Timezone)
            .FirstOrDefaultAsync(ct);
        return ResolveZone(savedZone);
    }

    private static TimeZoneInfo ResolveZone(string? zoneId)
    {
        if (string.IsNullOrWhiteSpace(zoneId))
            return TimeZoneInfo.Utc;
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    // Local midnight as a UTC instant; a zone whose clock skips midnight (DST gap) starts at the first valid hour.
    private static DateTime LocalMidnightToUtc(DateOnly date, TimeZoneInfo zone)
    {
        DateTime local = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        while (zone.IsInvalidTime(local))
            local = local.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }

    private static string ExtractProvider(string? data)
    {
        if (string.IsNullOrEmpty(data))
            return AuthEnums.Platform.Twitch;
        try
        {
            return JObject.Parse(data)["provider"]?.Value<string>() ?? AuthEnums.Platform.Twitch;
        }
        catch (Newtonsoft.Json.JsonException)
        {
            return AuthEnums.Platform.Twitch;
        }
    }

    private static long ExtractBits(string? data)
    {
        if (string.IsNullOrEmpty(data))
            return 0;
        try
        {
            return JObject.Parse(data)["bits"]?.Value<long?>() ?? 0;
        }
        catch (Newtonsoft.Json.JsonException)
        {
            return 0;
        }
    }

    // Every recipient of a gifted sub gets its own subscribe row. Only the paid ones are new subscribers.
    private async Task<int> PaidNewSubscribersAsync(
        Guid broadcasterId,
        StreamWindow window,
        CancellationToken ct
    )
    {
        List<string?> rows = await db
            .ChannelEvents.Where(e =>
                e.ChannelId == broadcasterId
                && e.Type == "channel.subscribe"
                && e.CreatedAt >= window.Start
                && e.CreatedAt < window.End
            )
            .Select(e => e.Data)
            .ToListAsync(ct);

        return rows.Count(data =>
            JsonNode.Parse(data ?? "{}") is JsonObject json
            && !new StreamFact("channel.subscribe", json).IsGiftRecipient
        );
    }

    /// <summary>Whole seconds from start to end — null while the stream is live or never stamped.</summary>
    // The stream's activity window: start to end, or "now" while it is still live.
    private StreamWindow ToWindow(Domain.Stream.Entities.Stream s) =>
        new(s.Id, s.StartedAt!.Value.UtcDateTime, (s.EndedAt ?? clock.GetUtcNow()).UtcDateTime);

    // Twitch ends a stream after 48 hours at most. A longer row was closed late (an offline event that never
    // came), so its end is not a real stream end and the bot reports no length rather than an invented one.
    private static readonly TimeSpan LongestStream = TimeSpan.FromHours(48);

    private static long? DurationSeconds(Domain.Stream.Entities.Stream s) =>
        s is { StartedAt: { } started, EndedAt: { } ended } && ended - started <= LongestStream
            ? (long)(ended - started).TotalSeconds
            : null;

    private async Task<List<ChannelAnalyticsDaily>> RangeRowsAsync(
        Guid broadcasterId,
        DateOnly from,
        DateOnly to,
        CancellationToken ct
    ) =>
        await db
            .ChannelAnalyticsDailies.Where(r =>
                r.BroadcasterId == broadcasterId && r.ActivityDate >= from && r.ActivityDate <= to
            )
            .ToListAsync(ct);

    private static long MetricValue(ViewerEngagementDaily e, TopViewerMetric metric) =>
        metric switch
        {
            TopViewerMetric.WatchSeconds => e.WatchSeconds,
            TopViewerMetric.Messages => e.MessageCount,
            TopViewerMetric.Commands => e.CommandCount,
            TopViewerMetric.Redemptions => e.RedemptionCount,
            TopViewerMetric.CurrencyEarned => e.CurrencyEarned,
            _ => 0,
        };

    private static double Pct(long current, long previous) =>
        previous == 0 ? 0 : Math.Round((current - previous) / (double)previous * 100, 2);

    private static bool IsValidRange(DateOnly from, DateOnly to) =>
        from <= to && to.DayNumber - from.DayNumber + 1 <= MaxRangeDays;
}
