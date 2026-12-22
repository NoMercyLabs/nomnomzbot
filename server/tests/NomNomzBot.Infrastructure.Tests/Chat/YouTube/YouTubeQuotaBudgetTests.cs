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
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.YouTube;
using NomNomzBot.Infrastructure.Chat.YouTube;
using NomNomzBot.Infrastructure.Music;

namespace NomNomzBot.Infrastructure.Tests.Chat.YouTube;

/// <summary>
/// Proves the daily YouTube quota budget: moderation may spend its share and no more, a refused call never
/// reaches YouTube, polling keeps its reserve, the day rolls at midnight Pacific, and a real quotaExceeded
/// answer empties the budget and starts the cooldown.
/// </summary>
public sealed class YouTubeQuotaBudgetTests
{
    private const string Token = "ya29.broadcaster-token";

    // 2026-07-01 12:00 UTC is 05:00 Pacific; the next Pacific midnight is 2026-07-02 07:00 UTC.
    private static readonly DateTimeOffset Noon = new(2026, 7, 1, 12, 0, 0, TimeSpan.Zero);

    private static (
        YouTubeLiveChatClient Client,
        YouTubeQuotaBudget Budget,
        YouTubeQuotaCooldown Cooldown,
        CountingHandler Handler,
        FakeTimeProvider Clock
    ) Build(params (HttpStatusCode Status, string Json)[] responses)
    {
        FakeTimeProvider clock = new(Noon);
        YouTubeQuotaCooldown cooldown = new(clock);
        YouTubeQuotaBudget budget = new(cooldown, clock);
        CountingHandler handler = new(responses);
        YouTubeLiveChatClient client = new(
            new Factory(handler),
            budget,
            NullLogger<YouTubeLiveChatClient>.Instance,
            NSubstitute.Substitute.For<NomNomzBot.Infrastructure.Identity.IProviderTokenRejections>()
        );
        return (client, budget, cooldown, handler, clock);
    }

    [Fact]
    public async Task Bans_run_until_the_moderation_share_is_spent_then_are_refused_without_a_YouTube_call()
    {
        (YouTubeLiveChatClient client, YouTubeQuotaBudget budget, _, CountingHandler handler, _) =
            Build((HttpStatusCode.OK, """{"id":"ban1"}"""));

        // 7,000 / 200 = 35 bans fit in the moderation share.
        for (int i = 0; i < 35; i++)
            (await client.BanUserAsync(Token, "chat1", $"UC{i}", null)).IsSuccess.Should().BeTrue();

        Result<string> refused = await client.BanUserAsync(Token, "chat1", "UC36", null);

        refused.IsFailure.Should().BeTrue();
        refused.ErrorCode.Should().Be("QUOTA_EXCEEDED");
        refused.ErrorMessage.Should().Contain("moderation").And.Contain("midnight");
        handler.Calls.Should().Be(35, "the refused ban must not reach YouTube");
        budget.RemainingUnits.Should().Be(YouTubeQuotaLimits.DailyUnits - 35 * 200);
    }

    [Fact]
    public async Task Unban_and_delete_draw_from_the_same_moderation_share()
    {
        (YouTubeLiveChatClient client, YouTubeQuotaBudget budget, _, CountingHandler handler, _) =
            Build((HttpStatusCode.NoContent, string.Empty));

        (await client.UnbanUserAsync(Token, "ban1")).IsSuccess.Should().BeTrue();
        (await client.DeleteMessageAsync(Token, "msg1")).IsSuccess.Should().BeTrue();

        handler.Calls.Should().Be(2);
        budget.RemainingUnits.Should().Be(YouTubeQuotaLimits.DailyUnits - 200 - 20);
    }

    [Fact]
    public async Task A_delete_that_would_pass_the_share_is_refused_while_polling_still_works()
    {
        (YouTubeLiveChatClient client, YouTubeQuotaBudget budget, _, CountingHandler handler, _) =
            Build((HttpStatusCode.OK, """{"items":[],"pollingIntervalMillis":5000}"""));
        // 6,990 spent on moderation leaves 10, which a 20-unit delete cannot use.
        budget.TryReserveModeration(6_990).Should().BeTrue();

        Result delete = await client.DeleteMessageAsync(Token, "msg1");
        Result<YouTubeLiveChatPage> poll = await client.ListMessagesAsync(Token, "chat1", null);

        delete.ErrorCode.Should().Be("QUOTA_EXCEEDED");
        poll.IsSuccess.Should().BeTrue("the polling reserve is never taken by moderation");
        handler.Calls.Should().Be(1, "only the poll reached YouTube");
        budget.RemainingUnits.Should().Be(YouTubeQuotaLimits.DailyUnits - 6_990 - 5);
    }

    [Fact]
    public async Task A_real_quotaExceeded_answer_empties_the_budget_and_starts_the_cooldown()
    {
        (
            YouTubeLiveChatClient client,
            YouTubeQuotaBudget budget,
            YouTubeQuotaCooldown cooldown,
            _,
            _
        ) = Build(
            (
                HttpStatusCode.Forbidden,
                """{"error":{"code":403,"errors":[{"reason":"quotaExceeded"}]}}"""
            )
        );

        Result result = await client.DeleteMessageAsync(Token, "msg1");

        result.ErrorCode.Should().Be("QUOTA_EXCEEDED");
        budget.RemainingUnits.Should().Be(0);
        cooldown.TryGetCoolingUntil(out DateTimeOffset until).Should().BeTrue();
        until.Should().Be(new DateTimeOffset(2026, 7, 2, 7, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task A_quotaExceeded_answer_to_a_poll_also_feeds_the_budget()
    {
        (YouTubeLiveChatClient client, YouTubeQuotaBudget budget, _, _, _) = Build(
            (
                HttpStatusCode.Forbidden,
                """{"error":{"code":403,"errors":[{"reason":"quotaExceeded"}]}}"""
            )
        );

        Result<YouTubeLiveChatPage> poll = await client.ListMessagesAsync(Token, "chat1", null);

        poll.ErrorCode.Should().Be("QUOTA_EXCEEDED");
        budget.RemainingUnits.Should().Be(0);
        budget.TryReserveModeration(20).Should().BeFalse("the cooldown holds moderation too");
    }

    [Fact]
    public void The_day_rolls_at_midnight_Pacific_and_the_counters_start_again()
    {
        FakeTimeProvider clock = new(Noon);
        YouTubeQuotaBudget budget = new(new YouTubeQuotaCooldown(clock), clock);
        budget.TryReserveModeration(7_000).Should().BeTrue();
        budget.TryReserveModeration(20).Should().BeFalse();

        clock.SetUtcNow(new(2026, 7, 2, 7, 0, 1, TimeSpan.Zero));

        budget.RemainingUnits.Should().Be(YouTubeQuotaLimits.DailyUnits);
        budget.TryReserveModeration(200).Should().BeTrue();
    }

    [Fact]
    public void The_moderation_share_is_seven_thousand_of_ten_thousand_units()
    {
        YouTubeQuotaLimits.ModerationDailyUnits.Should().Be(7_000);
        YouTubeQuotaLimits.DailyUnits.Should().Be(10_000);
    }

    private sealed class CountingHandler(params (HttpStatusCode Status, string Json)[] responses)
        : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            (HttpStatusCode status, string json) = responses[Math.Min(Calls, responses.Length - 1)];
            Calls++;
            return Task.FromResult(
                new HttpResponseMessage(status)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json"),
                }
            );
        }
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
