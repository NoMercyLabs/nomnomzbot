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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Kick;
using NomNomzBot.Infrastructure.Chat.Kick;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat.Kick;

/// <summary>
/// Proves the Kick transport's exact wire shapes against the verified public-v1 surface: send carries
/// content/type/broadcaster id (+ the native reply id) and parses the created message id; timeout POSTs
/// a minutes duration where ban omits it; unban is a bodied DELETE by (broadcaster, user); the 500-char
/// message and 100-char reason caps are enforced locally (no quota-burning guaranteed 400s); 401/403 map
/// to MISSING_SCOPE so an insufficient grant reads as a reauth need.
/// </summary>
public sealed class KickApiClientTests
{
    private const string Token = "kick-bearer-1";

    private static KickApiClient Build(StubHttpMessageHandler handler)
    {
        IHttpClientFactory factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient("kick").Returns(new HttpClient(handler));
        return new(
            factory,
            NullLogger<KickApiClient>.Instance,
            Substitute.For<NomNomzBot.Infrastructure.Identity.IProviderTokenRejections>()
        );
    }

    [Fact]
    public async Task Send_posts_the_message_into_the_channel_and_returns_the_message_id()
    {
        StubHttpMessageHandler handler = new(
            (HttpStatusCode.OK, """{"data":{"message_id":"a1b2","is_sent":true}}""")
        );
        KickApiClient sut = Build(handler);

        Result<string> result = await sut.SendMessageAsync(
            Token,
            12345,
            KickChatSender.Account,
            "hello kick"
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("a1b2");
        handler.LastRequest!.Method.Should().Be(HttpMethod.Post);
        handler.LastRequest.RequestUri!.ToString().Should().EndWith("/public/v1/chat");
        handler.LastRequest.Headers.Authorization!.Parameter.Should().Be(Token);
        string body = await handler.LastRequest.Content!.ReadAsStringAsync();
        body.Should().Contain("hello kick").And.Contain("12345").And.Contain("\"user\"");
    }

    [Fact]
    public async Task Send_threads_a_native_reply_when_a_reply_id_is_given()
    {
        StubHttpMessageHandler handler = new(
            (HttpStatusCode.OK, """{"data":{"message_id":"a1b3","is_sent":true}}""")
        );
        KickApiClient sut = Build(handler);

        Result<string> result = await sut.SendMessageAsync(
            Token,
            12345,
            KickChatSender.Account,
            "threaded",
            replyToMessageId: "parent-9"
        );

        result.IsSuccess.Should().BeTrue();
        string body = await handler.LastRequest!.Content!.ReadAsStringAsync();
        body.Should().Contain("parent-9");
    }

    [Fact]
    public async Task Send_as_the_streamers_own_account_uses_type_user_and_carries_the_broadcaster_id()
    {
        StubHttpMessageHandler handler = new(
            (HttpStatusCode.OK, """{"data":{"message_id":"a1b4","is_sent":true}}""")
        );
        KickApiClient sut = Build(handler);

        await sut.SendMessageAsync(Token, 12345, KickChatSender.Account, "hello kick");

        string body = await handler.LastRequest!.Content!.ReadAsStringAsync();
        body.Should().Contain("\"type\":\"user\"").And.Contain("\"broadcaster_user_id\":12345");
    }

    [Fact]
    public async Task Send_as_the_bot_of_the_app_uses_type_bot_and_omits_the_broadcaster_id()
    {
        StubHttpMessageHandler handler = new(
            (HttpStatusCode.OK, """{"data":{"message_id":"a1b5","is_sent":true}}""")
        );
        KickApiClient sut = Build(handler);

        Result<string> result = await sut.SendMessageAsync(
            Token,
            12345,
            KickChatSender.AppBot,
            "hello kick"
        );

        result.IsSuccess.Should().BeTrue();
        string body = await handler.LastRequest!.Content!.ReadAsStringAsync();
        body.Should().Contain("\"type\":\"bot\"").And.NotContain("broadcaster_user_id");
    }

    [Fact]
    public async Task Send_rejects_an_over_500_char_message_before_any_call()
    {
        StubHttpMessageHandler handler = new((HttpStatusCode.OK, "{}"));
        KickApiClient sut = Build(handler);

        Result<string> result = await sut.SendMessageAsync(
            Token,
            12345,
            KickChatSender.Account,
            new('k', 501)
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        handler.LastRequest.Should().BeNull();
    }

    [Fact]
    public async Task Timeout_posts_a_minutes_duration_where_ban_omits_it()
    {
        StubHttpMessageHandler handler = new((HttpStatusCode.OK, "{}"), (HttpStatusCode.OK, "{}"));
        KickApiClient sut = Build(handler);

        (await sut.TimeoutUserAsync(Token, 12345, 678, 10, "spam")).IsSuccess.Should().BeTrue();
        string timeoutBody = await handler.LastRequest!.Content!.ReadAsStringAsync();
        handler.LastRequest.RequestUri!.ToString().Should().EndWith("/public/v1/moderation/bans");
        timeoutBody.Should().Contain("\"duration\":10").And.Contain("678").And.Contain("spam");

        (await sut.BanUserAsync(Token, 12345, 678, "worse")).IsSuccess.Should().BeTrue();
        string banBody = await handler.LastRequest!.Content!.ReadAsStringAsync();
        banBody.Should().NotContain("duration").And.Contain("worse");
    }

    [Fact]
    public async Task A_moderation_reason_is_truncated_to_kicks_100_char_cap()
    {
        StubHttpMessageHandler handler = new((HttpStatusCode.OK, "{}"));
        KickApiClient sut = Build(handler);
        string longReason = new('r', 150);

        await sut.BanUserAsync(Token, 12345, 678, longReason);

        string body = await handler.LastRequest!.Content!.ReadAsStringAsync();
        body.Should().Contain(new('r', 100)).And.NotContain(new('r', 101));
    }

    [Fact]
    public async Task Unban_is_a_bodied_delete_by_broadcaster_and_user()
    {
        StubHttpMessageHandler handler = new((HttpStatusCode.NoContent, "{}"));
        KickApiClient sut = Build(handler);

        Result result = await sut.UnbanUserAsync(Token, 12345, 678);

        result.IsSuccess.Should().BeTrue();
        handler.LastRequest!.Method.Should().Be(HttpMethod.Delete);
        handler.LastRequest.RequestUri!.ToString().Should().EndWith("/public/v1/moderation/bans");
        string body = await handler.LastRequest.Content!.ReadAsStringAsync();
        body.Should().Contain("12345").And.Contain("678");
    }

    [Fact]
    public async Task Delete_message_targets_the_message_id_route()
    {
        StubHttpMessageHandler handler = new((HttpStatusCode.NoContent, "{}"));
        KickApiClient sut = Build(handler);

        Result result = await sut.DeleteMessageAsync(Token, "m-9");

        result.IsSuccess.Should().BeTrue();
        handler.LastRequest!.Method.Should().Be(HttpMethod.Delete);
        handler.LastRequest.RequestUri!.ToString().Should().EndWith("/public/v1/chat/m-9");
    }

    [Fact]
    public async Task List_subscriptions_parses_the_data_items()
    {
        StubHttpMessageHandler handler = new(
            (
                HttpStatusCode.OK,
                """{"data":[{"id":"s1","event":"chat.message.sent","version":1,"method":"webhook","broadcaster_user_id":12345}]}"""
            )
        );
        KickApiClient sut = Build(handler);

        Result<IReadOnlyList<KickEventSubscription>> result = await sut.ListEventSubscriptionsAsync(
            Token
        );

        result.IsSuccess.Should().BeTrue();
        result
            .Value.Should()
            .ContainSingle()
            .Which.Should()
            .Be(new KickEventSubscription("s1", "chat.message.sent", 1, "webhook", 12345));
        handler
            .LastRequest!.RequestUri!.ToString()
            .Should()
            .EndWith("/public/v1/events/subscriptions");
    }

    [Fact]
    public async Task Subscribe_posts_every_requested_event_over_the_webhook_transport()
    {
        StubHttpMessageHandler handler = new(
            (
                HttpStatusCode.OK,
                """{"data":[{"name":"chat.message.sent","version":1,"subscription_id":"s1","error":""},{"name":"livestream.status.updated","version":1,"subscription_id":"s2","error":""}]}"""
            )
        );
        KickApiClient sut = Build(handler);

        Result result = await sut.SubscribeAsync(
            Token,
            [new("chat.message.sent", 1), new("livestream.status.updated", 1)]
        );

        result.IsSuccess.Should().BeTrue();
        string body = await handler.LastRequest!.Content!.ReadAsStringAsync();
        body.Should()
            .Contain("chat.message.sent")
            .And.Contain("livestream.status.updated")
            .And.Contain("\"version\":1")
            .And.Contain("webhook");
    }

    [Fact]
    public async Task Subscribe_with_no_events_never_hits_the_api()
    {
        StubHttpMessageHandler handler = new();
        KickApiClient sut = Build(handler);

        Result result = await sut.SubscribeAsync(Token, []);

        result.IsSuccess.Should().BeTrue();
        handler.LastRequest.Should().BeNull();
    }

    [Fact]
    public async Task Subscribe_surfaces_a_per_item_error_instead_of_pretending()
    {
        // Kick's create is per-event: a 200 can still carry an item error (limits) — a caller believing
        // the subscription exists would wait forever for webhooks that never come.
        StubHttpMessageHandler handler = new(
            (
                HttpStatusCode.OK,
                """{"data":[{"name":"chat.message.sent","version":1,"error":"subscription limit reached"}]}"""
            )
        );
        KickApiClient sut = Build(handler);

        Result result = await sut.SubscribeAsync(Token, [new("chat.message.sent", 1)]);

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Contain("subscription limit reached");
    }

    [Fact]
    public async Task Get_channel_parses_title_category_and_live_viewer_count()
    {
        StubHttpMessageHandler handler = new(
            (
                HttpStatusCode.OK,
                """{"data":[{"broadcaster_user_id":12345,"stream_title":"Bird up!","category":{"id":5,"name":"Just Chatting"},"stream":{"is_live":true,"viewer_count":42}}]}"""
            )
        );
        KickApiClient sut = Build(handler);

        Result<KickChannel> result = await sut.GetChannelAsync(Token, 12345);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new KickChannel(12345, "Bird up!", "Just Chatting", 5, true, 42));
        handler
            .LastRequest!.RequestUri!.ToString()
            .Should()
            .EndWith("/public/v1/channels?broadcaster_user_id=12345");
    }

    [Fact]
    public async Task Get_channel_reports_not_found_when_kick_returns_no_channel()
    {
        StubHttpMessageHandler handler = new((HttpStatusCode.OK, """{"data":[]}"""));
        KickApiClient sut = Build(handler);

        Result<KickChannel> result = await sut.GetChannelAsync(Token, 12345);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task Update_channel_patches_title_and_category_id_on_the_own_channel()
    {
        StubHttpMessageHandler handler = new((HttpStatusCode.OK, "{}"));
        KickApiClient sut = Build(handler);

        Result result = await sut.UpdateChannelAsync(Token, "New title!", 5);

        result.IsSuccess.Should().BeTrue();
        handler.LastRequest!.Method.Should().Be(HttpMethod.Patch);
        handler.LastRequest.RequestUri!.ToString().Should().EndWith("/public/v1/channels");
        string body = await handler.LastRequest.Content!.ReadAsStringAsync();
        body.Should().Contain("New title!").And.Contain("\"category_id\":5");
    }

    [Fact]
    public async Task A_refused_channel_update_carries_kicks_reason()
    {
        StubHttpMessageHandler handler = new(
            (HttpStatusCode.BadRequest, """{"message":"Title is too long."}""")
        );
        KickApiClient sut = Build(handler);

        Result result = await sut.UpdateChannelAsync(Token, "New title!", null);

        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        result.ErrorDetail.Should().Be("Title is too long.");
    }

    [Fact]
    public async Task A_403_maps_to_missing_scope()
    {
        StubHttpMessageHandler handler = new((HttpStatusCode.Forbidden, "{}"));
        KickApiClient sut = Build(handler);

        Result<string> result = await sut.SendMessageAsync(
            Token,
            12345,
            KickChatSender.Account,
            "hi"
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("MISSING_SCOPE");
    }

    [Fact]
    public async Task A_category_is_found_by_its_exact_name_whatever_the_case()
    {
        StubHttpMessageHandler handler = new(
            (
                HttpStatusCode.OK,
                """{"data":[{"id":7,"name":"Chess Variants"},{"id":9,"name":"Chess"}]}"""
            )
        );
        KickApiClient sut = Build(handler);

        Result<KickCategoryMatch> result = await sut.FindCategoryAsync(Token, "chess");

        result.Value.Should().Be(new KickCategoryMatch(9, "Chess"));
        handler.LastRequest!.Method.Should().Be(HttpMethod.Get);
        handler
            .LastRequest.RequestUri!.AbsoluteUri.Should()
            .Be("https://api.kick.com/public/v2/categories?name=chess&limit=1000");
        handler.LastRequest.Headers.Authorization!.Parameter.Should().Be(Token);
    }

    [Theory]
    [InlineData("Chess & Go", "Chess%20%26%20Go")]
    [InlineData("Chess", "Chess")]
    public async Task A_category_that_only_looks_alike_is_not_found(string name, string inAddress)
    {
        StubHttpMessageHandler handler = new(
            (HttpStatusCode.OK, """{"data":[{"id":7,"name":"Chess Variants"}]}""")
        );
        KickApiClient sut = Build(handler);

        Result<KickCategoryMatch> result = await sut.FindCategoryAsync(Token, name);

        result.ErrorCode.Should().Be("NOT_FOUND");
        handler.LastRequest!.RequestUri!.AbsoluteUri.Should().Contain($"name={inAddress}&");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(101)]
    public async Task A_category_name_kick_cannot_look_up_is_not_found_without_a_call(int length)
    {
        StubHttpMessageHandler handler = new((HttpStatusCode.BadRequest, "{}"));
        KickApiClient sut = Build(handler);

        Result<KickCategoryMatch> result = await sut.FindCategoryAsync(Token, new('k', length));

        result.ErrorCode.Should().Be("NOT_FOUND");
        handler.LastRequest.Should().BeNull();
    }

    /// <summary>Sequential scripted responses + the last request captured (content pre-buffered so body
    /// assertions survive disposal) — same shape as the YouTube client test stub.</summary>
    private sealed class StubHttpMessageHandler(
        params (HttpStatusCode Status, string Json)[] responses
    ) : HttpMessageHandler
    {
        private int _index;

        public HttpRequestMessage? LastRequest { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            if (request.Content is not null)
                await request.Content.LoadIntoBufferAsync(cancellationToken);
            LastRequest = request;

            (HttpStatusCode status, string json) = responses[
                Math.Min(_index++, responses.Length - 1)
            ];
            return new(status)
            {
                Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
            };
        }
    }
}
