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

using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.YouTube;
using NomNomzBot.Infrastructure.Community;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Tests.Music;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Community;

/// <summary>
/// Owner goal 2026-12-11: the YouTube subscriber count shows where the Twitch follower and subscriber numbers
/// show. It comes from <c>channels.list part=statistics&amp;mine=true</c> and is never a made-up zero.
/// </summary>
public sealed class YouTubeChannelStatsServiceTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000e3be6");

    private static (
        YouTubeChannelStatsService Sut,
        RecordingHttpHandler Http,
        IYouTubeQuotaBudget Budget
    ) Build(string? accessToken = "token-1")
    {
        RecordingHttpHandler http = new();
        IYouTubeAccessTokenProvider tokens = Substitute.For<IYouTubeAccessTokenProvider>();
        tokens.GetAccessTokenAsync(Channel, Arg.Any<CancellationToken>()).Returns(accessToken);
        IYouTubeQuotaBudget budget = Substitute.For<IYouTubeQuotaBudget>();

        return (
            new(
                new SingleHandlerClientFactory(http),
                tokens,
                budget,
                new FakeCache(),
                NullLogger<YouTubeChannelStatsService>.Instance,
                Substitute.For<IProviderTokenRejections>()
            ),
            http,
            budget
        );
    }

    private sealed class FakeCache : ICacheService
    {
        private readonly Dictionary<string, object?> _store = [];

        public Task<T?> GetAsync<T>(string key, CancellationToken ct = default) =>
            Task.FromResult(_store.TryGetValue(key, out object? value) ? (T?)value : default);

        public Task SetAsync<T>(
            string key,
            T value,
            TimeSpan? expiry = null,
            CancellationToken ct = default
        )
        {
            _store[key] = value;
            return Task.CompletedTask;
        }

        public Task RemoveAsync(string key, CancellationToken ct = default)
        {
            _store.Remove(key);
            return Task.CompletedTask;
        }

        public Task<bool> ExistsAsync(string key, CancellationToken ct = default) =>
            Task.FromResult(_store.ContainsKey(key));
    }

    private static bool IsChannels(HttpRequestMessage request) =>
        request.RequestUri!.AbsolutePath.EndsWith("/youtube/v3/channels", StringComparison.Ordinal);

    private const string Shown = """
        { "items": [ { "statistics": { "subscriberCount": "1234", "hiddenSubscriberCount": false, "viewCount": "99" } } ] }
        """;

    private const string Hidden = """
        { "items": [ { "statistics": { "subscriberCount": "0", "hiddenSubscriberCount": true } } ] }
        """;

    [Fact]
    public async Task The_count_is_read_from_the_own_channel_statistics_with_the_streamers_bearer()
    {
        (YouTubeChannelStatsService sut, RecordingHttpHandler http, IYouTubeQuotaBudget budget) =
            Build();
        http.RespondWhen(IsChannels, HttpStatusCode.OK, Shown);

        Result<int> result = await sut.GetSubscriberCountAsync(Channel);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(1234);
        http.RequestUrls.Should()
            .ContainSingle()
            .Which.Should()
            .Be("GET https://www.googleapis.com/youtube/v3/channels?part=statistics&mine=true");
        budget.Received(1).Record(YouTubeQuotaLimits.LightReadCost);
    }

    [Fact]
    public async Task A_hidden_count_is_a_failure_never_a_zero()
    {
        (YouTubeChannelStatsService sut, RecordingHttpHandler http, _) = Build();
        http.RespondWhen(IsChannels, HttpStatusCode.OK, Hidden);

        Result<int> result = await sut.GetSubscriberCountAsync(Channel);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(YouTubeChannelStatsErrors.Hidden);
    }

    [Fact]
    public async Task The_answer_is_kept_so_the_second_read_costs_no_call_and_no_quota()
    {
        (YouTubeChannelStatsService sut, RecordingHttpHandler http, IYouTubeQuotaBudget budget) =
            Build();
        http.RespondWhen(IsChannels, HttpStatusCode.OK, Shown);

        await sut.GetSubscriberCountAsync(Channel);
        Result<int> again = await sut.GetSubscriberCountAsync(Channel);

        again.Value.Should().Be(1234);
        http.RequestUrls.Should().HaveCount(1);
        budget.Received(1).Record(Arg.Any<int>());
    }

    [Fact]
    public async Task A_hidden_count_is_kept_too_so_it_is_not_asked_again_for_five_minutes()
    {
        (YouTubeChannelStatsService sut, RecordingHttpHandler http, _) = Build();
        http.RespondWhen(IsChannels, HttpStatusCode.OK, Hidden);

        await sut.GetSubscriberCountAsync(Channel);
        Result<int> again = await sut.GetSubscriberCountAsync(Channel);

        again.ErrorCode.Should().Be(YouTubeChannelStatsErrors.Hidden);
        http.RequestUrls.Should().HaveCount(1);
    }

    [Fact]
    public async Task A_channel_without_a_YouTube_connection_makes_no_call()
    {
        (YouTubeChannelStatsService sut, RecordingHttpHandler http, _) = Build(accessToken: null);

        Result<int> result = await sut.GetSubscriberCountAsync(Channel);

        result.ErrorCode.Should().Be(YouTubeChannelStatsErrors.NotConnected);
        http.RequestUrls.Should().BeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "MISSING_SCOPE")]
    [InlineData(HttpStatusCode.Unauthorized, "MISSING_SCOPE")]
    [InlineData(HttpStatusCode.InternalServerError, "SERVICE_UNAVAILABLE")]
    public async Task A_refused_or_broken_read_is_a_failure_with_its_own_code(
        HttpStatusCode status,
        string code
    )
    {
        (YouTubeChannelStatsService sut, RecordingHttpHandler http, _) = Build();
        http.RespondWhen(IsChannels, status, "{}");

        Result<int> result = await sut.GetSubscriberCountAsync(Channel);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(code);
    }

    [Fact]
    public async Task An_answer_without_a_channel_is_not_found_and_is_not_kept()
    {
        (YouTubeChannelStatsService sut, RecordingHttpHandler http, _) = Build();
        http.RespondWhen(IsChannels, HttpStatusCode.OK, """{ "items": [] }""");

        Result<int> first = await sut.GetSubscriberCountAsync(Channel);
        await sut.GetSubscriberCountAsync(Channel);

        first.ErrorCode.Should().Be("NOT_FOUND");
        http.RequestUrls.Should().HaveCount(2);
    }
}
