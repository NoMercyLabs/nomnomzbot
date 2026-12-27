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

using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Application.Contracts.Analytics;

/// <summary>Per-channel analytics reads (analytics.md §3.3) over the projected daily roll-ups.</summary>
public interface IChannelAnalyticsService
{
    /// <summary>The channel daily aggregate series (M.8) over a date range — the chart/time-series source.</summary>
    Task<Result<IReadOnlyList<ChannelAnalyticsDailyDto>>> GetDailySeriesAsync(
        Guid broadcasterId,
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default
    );

    /// <summary>Headline totals over a range + deltas vs the preceding equal-length window (folds M.8).</summary>
    Task<Result<ChannelAnalyticsSummaryDto>> GetSummaryAsync(
        Guid broadcasterId,
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default
    );

    /// <summary>Top viewers over a range by a chosen metric (folds M.7) — respects M.1 analytics opt-out.</summary>
    Task<Result<IReadOnlyList<TopViewerDto>>> GetTopViewersAsync(
        Guid broadcasterId,
        TopViewerMetric metric,
        DateOnly from,
        DateOnly to,
        int top,
        CancellationToken ct = default
    );

    /// <summary>The channel's stream history, newest first — the per-stream analytics entry point.</summary>
    Task<Result<PagedList<StreamListItemDto>>> ListStreamsAsync(
        Guid broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    );

    /// <summary>One stream's per-stream aggregates, window-folded between its start and end (or now while live).</summary>
    Task<Result<StreamAnalyticsDto>> GetStreamAsync(
        Guid broadcasterId,
        string streamId,
        CancellationToken ct = default
    );

    /// <summary>
    /// The channel's activity over a range, broken out by streaming platform (D1 — one channel, many
    /// platform connections). Only providers with real activity in the range appear; only metrics whose
    /// source event carries a platform tag are broken out (see <see cref="ChannelAnalyticsPlatformSummaryDto"/>).
    /// </summary>
    Task<Result<IReadOnlyList<ChannelAnalyticsPlatformSummaryDto>>> GetPlatformSummaryAsync(
        Guid broadcasterId,
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default
    );

    /// <summary>
    /// When chat is busy: stored chat messages over a range (local dates in the channel's time zone) as
    /// weekday x hour cells, bucketed in that zone. Only non-empty cells are returned.
    /// </summary>
    Task<Result<ChannelChatHoursDto>> GetChatHoursAsync(
        Guid broadcasterId,
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default
    );

    /// <summary>
    /// The different people who chatted per calendar month over a range, oldest first. A person who chatted
    /// on many days of a month counts once. Only months with a chatter are returned.
    /// </summary>
    Task<Result<IReadOnlyList<ChannelMonthlyChattersDto>>> GetMonthlyChattersAsync(
        Guid broadcasterId,
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default
    );

    /// <summary>
    /// What chat runs: the channel's commands over a range (local dates in the channel's time zone),
    /// ranked by successful runs, at most <paramref name="top"/> of them.
    /// </summary>
    Task<Result<IReadOnlyList<TopCommandDto>>> GetTopCommandsAsync(
        Guid broadcasterId,
        DateOnly from,
        DateOnly to,
        int top,
        CancellationToken ct = default
    );
}
