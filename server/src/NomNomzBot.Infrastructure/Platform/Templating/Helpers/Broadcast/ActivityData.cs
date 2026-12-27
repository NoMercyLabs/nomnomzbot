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

using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Analytics;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Dashboard.Dtos;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Templating.Helpers.Stream;

namespace NomNomzBot.Infrastructure.Platform.Templating.Helpers.Broadcast;

/// <summary>
/// The chat activity of ONE render: the in-memory ring for the rolling windows, and each outside source
/// (stream stats, daily analytics, the chatter list, the chat-hours grid) fetched at most once.
/// </summary>
internal sealed class ActivityData
{
    private const string ItemKey = "activity.data";
    private const int BusiestLookbackDays = 90;

    // Enough to step over every opted-out viewer at the head of the day's ranking.
    private const int TopViewerCandidates = 1000;

    private readonly IServiceScopeFactory _scopes;
    private readonly Guid _channelId;

    // The channel whose config the reply runs: the one key all platforms of the streamer share.
    private readonly Guid _streamerId;
    private readonly BroadcastMemo<IReadOnlyList<Guid>> _platformIds;
    private readonly BroadcastMemo<HiddenPeople> _hidden;
    private readonly ChatActivityRing _ring;
    private readonly StreamHelperData _stream;
    private readonly BroadcastMemo<long?> _messagesToday;
    private readonly BroadcastMemo<TopViewerDto?> _topToday;
    private readonly BroadcastMemo<long?> _chattersNow;
    private readonly BroadcastMemo<ChannelChatHoursDto?> _chatHours;

    private ActivityData(
        TemplateRenderScope scope,
        Guid channelId,
        IServiceScopeFactory scopes,
        ChatActivityRing ring,
        Random random
    )
    {
        _scopes = scopes;
        _channelId = channelId;
        _streamerId = scope.Channel?.ConfigBroadcasterId ?? channelId;
        _platformIds = new(ReadPlatformIdsAsync);
        _hidden = new(ReadHiddenAsync);
        _ring = ring;
        Random = random;
        _stream = StreamHelperData.For(scope, scopes);
        DateOnly today = DateOnly.FromDateTime(
            BroadcastText.Local(scope.Now, scope.Timezone).DateTime
        );

        _messagesToday = new(ct => ReadMessagesTodayAsync(today, ct));
        _topToday = new(ct => ReadTopShownAsync(today, ct));
        _chattersNow = new(async ct =>
            await BroadcastFetch.RunAsync<ITwitchChatAssetsApi, TwitchPage<TwitchChatter>>(
                scopes,
                (api, token) =>
                    api.GetChattersAsync(channelId, new TwitchPageRequest(PageSize: 1), token),
                ct
            ) switch
            {
                { } page => page.Total,
                _ => null,
            }
        );
        _chatHours = new(ct =>
            BroadcastFetch.RunAsync<IChannelAnalyticsService, ChannelChatHoursDto>(
                scopes,
                (api, token) =>
                    api.GetChatHoursAsync(
                        channelId,
                        today.AddDays(-BusiestLookbackDays),
                        today,
                        token
                    ),
                ct
            )
        );
    }

    public Random Random { get; }

    /// <summary>The render's activity data; null when the render has no channel.</summary>
    public static ActivityData? For(
        TemplateRenderScope scope,
        IServiceScopeFactory scopes,
        ChatActivityRing ring,
        Random random
    )
    {
        if (scope.BroadcasterId is not { } channelId)
            return null;

        if (scope.Items.TryGetValue(ItemKey, out object? kept) && kept is ActivityData data)
            return data;

        ActivityData created = new(scope, channelId, scopes, ring, random);
        scope.Items[ItemKey] = created;
        return created;
    }

    /// <summary>The messages of the last <paramref name="span"/>, oldest first.</summary>
    public IReadOnlyList<ChatActivityEntry> Recent(TimeSpan span) => _ring.Since(_streamerId, span);

    /// <summary>The loaded live state of every platform of the streamer, <paramref name="own"/> first.</summary>
    public IReadOnlyList<ChannelContext> PlatformChannels(ChannelContext own)
    {
        using IServiceScope services = _scopes.CreateScope();
        IChannelRegistry? registry = services.ServiceProvider.GetService<IChannelRegistry>();
        return
        [
            own,
            .. (registry?.GetAll() ?? []).Where(channel =>
                channel.ConfigBroadcasterId == _streamerId
                && channel.BroadcasterId != own.BroadcasterId
            ),
        ];
    }

    /// <summary>The latest stream's stats for one metric; null when there is no stream or the read fails.</summary>
    public Task<StreamStatsDto?> StatsAsync(string metric, CancellationToken ct) =>
        _stream.StatsAsync([metric], ct);

    public Task<long?> MessagesTodayAsync(CancellationToken ct) => _messagesToday.GetAsync(ct);

    public Task<TopViewerDto?> TopTodayAsync(CancellationToken ct) => _topToday.GetAsync(ct);

    public Task<long?> ChattersNowAsync(CancellationToken ct) => _chattersNow.GetAsync(ct);

    public Task<ChannelChatHoursDto?> ChatHoursAsync(CancellationToken ct) =>
        _chatHours.GetAsync(ct);

    /// <summary>Each viewer who may be named and wrote in the last <paramref name="span"/>: their latest message and count.</summary>
    public async Task<IReadOnlyList<(ChatActivityEntry Last, int Messages)>> ShownAuthorsAsync(
        TimeSpan span,
        CancellationToken ct
    )
    {
        IReadOnlyList<ChatActivityEntry> recent = Recent(span);
        if (recent.Count == 0)
            return [];

        HiddenPeople hidden = await _hidden.GetAsync(ct);
        return
        [
            .. recent
                .GroupBy(entry => (entry.Provider, entry.UserId))
                .Where(author => !hidden.HasAccount(author.Key.Provider, author.Key.UserId))
                .Select(author => (author.Last(), author.Count())),
        ];
    }

    // A database that cannot be read leaves the reply's own channel, never another one.
    private async Task<IReadOnlyList<Guid>> ReadPlatformIdsAsync(CancellationToken ct)
    {
        List<Guid>? ids = await BroadcastFetch.RunAsync<IApplicationDbContext, List<Guid>>(
            _scopes,
            async (db, token) =>
                Result.Success(await ConfigOwner.ChannelsRunningAsync(db, _streamerId, token)),
            ct
        );
        return ids is null ? [_channelId] : [.. ids.Union([_channelId])];
    }

    // Opted out on one platform of the streamer is opted out of the sums over all of them.
    private async Task<HiddenPeople> ReadHiddenAsync(CancellationToken ct)
    {
        IReadOnlyList<Guid> channels = await _platformIds.GetAsync(ct);
        using IServiceScope services = _scopes.CreateScope();
        IApplicationDbContext db =
            services.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        HashSet<Guid> userIds = [];
        HashSet<(string Platform, string Id)> accounts = [];
        foreach (Guid channel in channels)
        {
            HiddenPeople hidden = await db.HiddenFromBoardsAsync(channel, ct);
            userIds.UnionWith(hidden.UserIds);
            accounts.UnionWith(hidden.Accounts);
        }

        return new(userIds, accounts);
    }

    private async Task<long?> ReadMessagesTodayAsync(DateOnly today, CancellationToken ct)
    {
        long total = 0;
        foreach (Guid channel in await _platformIds.GetAsync(ct))
        {
            IReadOnlyList<ChannelAnalyticsDailyDto>? days = await BroadcastFetch.RunAsync<
                IChannelAnalyticsService,
                IReadOnlyList<ChannelAnalyticsDailyDto>
            >(_scopes, (api, token) => api.GetDailySeriesAsync(channel, today, today, token), ct);
            // Half a sum is a wrong number; print none.
            if (days is null)
                return null;

            total += days.Sum(d => d.TotalMessages);
        }

        return total;
    }

    private async Task<TopViewerDto?> ReadTopShownAsync(DateOnly today, CancellationToken ct)
    {
        List<TopViewerDto> rows = [];
        foreach (Guid channel in await _platformIds.GetAsync(ct))
        {
            IReadOnlyList<TopViewerDto>? top = await BroadcastFetch.RunAsync<
                IChannelAnalyticsService,
                IReadOnlyList<TopViewerDto>
            >(
                _scopes,
                (api, token) =>
                    api.GetTopViewersAsync(
                        channel,
                        TopViewerMetric.Messages,
                        today,
                        today,
                        TopViewerCandidates,
                        token
                    ),
                ct
            );
            if (top is null)
                return null;

            rows.AddRange(top);
        }

        if (rows.Count == 0)
            return null;

        HiddenPeople hidden = await _hidden.GetAsync(ct);
        return rows.GroupBy(viewer => viewer.ViewerUserId)
            .Where(viewer => !hidden.UserIds.Contains(viewer.Key))
            .Select(viewer =>
                viewer.First() with
                {
                    MetricValue = viewer.Sum(row => row.MetricValue),
                }
            )
            .OrderByDescending(viewer => viewer.MetricValue)
            .FirstOrDefault();
    }
}
