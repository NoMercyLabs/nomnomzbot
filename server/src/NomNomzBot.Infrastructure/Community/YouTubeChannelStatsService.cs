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

using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.YouTube;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Transport;

namespace NomNomzBot.Infrastructure.Community;

/// <summary>
/// Reads the subscriber count from <c>channels.list part=statistics&amp;mine=true</c> (YouTube Data API v3,
/// 1 quota unit). A channel that hides its count answers <c>hiddenSubscriberCount: true</c>; that is a failure,
/// never a zero. Both answers are kept five minutes, because the count is asked on every overlay load.
/// </summary>
public sealed class YouTubeChannelStatsService(
    IHttpClientFactory httpClientFactory,
    IYouTubeAccessTokenProvider tokens,
    IYouTubeQuotaBudget budget,
    ICacheService cache,
    ILogger<YouTubeChannelStatsService> logger,
    IProviderTokenRejections rejections
) : IYouTubeChannelStatsService
{
    private const string Url =
        "https://www.googleapis.com/youtube/v3/channels?part=statistics&mine=true";

    private static readonly TimeSpan CountTtl = TimeSpan.FromMinutes(5);

    private readonly HttpClient _http = httpClientFactory.CreateClient("youtube");

    public async Task<Result<int>> GetSubscriberCountAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        string key = $"youtube:subscribers:count:{broadcasterId}";
        if (await cache.GetAsync<KeptCount>(key, ct) is { } kept)
            return kept.Value is { } number ? Result.Success(number) : Hidden();

        string? accessToken = await tokens.GetAccessTokenAsync(broadcasterId, ct);
        if (accessToken is null)
            return Result.Failure<int>(
                "The channel has no YouTube connection.",
                YouTubeChannelStatsErrors.NotConnected
            );

        Result<StatisticsResponse> read = await ReadAsync(accessToken, ct);
        if (read.IsFailure)
            return Result.Failure<int>(read.ErrorMessage!, read.ErrorCode!);

        Statistics? stats = read.Value.Items?.FirstOrDefault()?.Statistics;
        if (stats is null)
            return Result.Failure<int>("The YouTube channel was not found.", "NOT_FOUND");

        int? count = stats.HiddenSubscriberCount ? null : ParseCount(stats.SubscriberCount);
        await cache.SetAsync(key, new KeptCount(count), CountTtl, ct);
        return count is { } shown ? Result.Success(shown) : Hidden();
    }

    private static Result<int> Hidden() =>
        Result.Failure<int>(
            "The streamer hides the YouTube subscriber count.",
            YouTubeChannelStatsErrors.Hidden
        );

    private static int? ParseCount(string? text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) switch
        {
            true => parsed,
            false => null,
        };

    private async Task<Result<StatisticsResponse>> ReadAsync(
        string accessToken,
        CancellationToken ct
    )
    {
        HttpRequestMessage request = new(HttpMethod.Get, Url);
        request.Headers.Authorization = new("Bearer", accessToken);
        budget.Record(YouTubeQuotaLimits.LightReadCost);

        try
        {
            HttpResponseMessage response = await _http.SendAsync(request, ct);
            await rejections.ReportAsync(request, response, ct);
            if (response.IsSuccessStatusCode)
                return Result.Success(
                    await response.Content.ReadFromJsonAsync<StatisticsResponse>(
                        ProviderJson.Web,
                        ct
                    ) ?? new StatisticsResponse()
                );

            logger.LogDebug(
                "YouTube channel statistics read failed: {Status}",
                response.StatusCode
            );
            return Failed(response.StatusCode);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "YouTube channel statistics read threw");
            return Failed(null);
        }
    }

    private static Result<StatisticsResponse> Failed(HttpStatusCode? status) =>
        status switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                Result.Failure<StatisticsResponse>(
                    "YouTube did not allow the channel statistics to be read.",
                    "MISSING_SCOPE"
                ),
            _ => Result.Failure<StatisticsResponse>(
                "YouTube is temporarily unavailable.",
                "SERVICE_UNAVAILABLE"
            ),
        };

    /// <summary>The kept count (null = hidden), as a type a cache can hold and tell from "nothing kept".</summary>
    private sealed record KeptCount(int? Value);

    private sealed class StatisticsResponse
    {
        [JsonPropertyName("items")]
        public List<ChannelItem>? Items { get; set; }
    }

    private sealed class ChannelItem
    {
        [JsonPropertyName("statistics")]
        public Statistics? Statistics { get; set; }
    }

    private sealed class Statistics
    {
        // YouTube sends the count as a string of digits.
        [JsonPropertyName("subscriberCount")]
        public string? SubscriberCount { get; set; }

        [JsonPropertyName("hiddenSubscriberCount")]
        public bool HiddenSubscriberCount { get; set; }
    }
}
