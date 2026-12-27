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
using System.Net.Http.Headers;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Kick;
using NomNomzBot.Infrastructure.Chat.Kick;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Resilience;
using NSubstitute;
using Polly.Timeout;

namespace NomNomzBot.Infrastructure.Tests.Chat.Kick;

/// <summary>
/// How often a call reaches Kick, over the real registration of the "kick" client (<c>AddHttpClient("kick")
/// .AddKickResilienceHandler()</c>, as in <c>DependencyInjection.cs</c>). A chat line goes out once unless Kick
/// said it did not take it; every other call is tried again after a passing failure.
/// </summary>
public sealed class KickApiClientResilienceTests
{
    /// <summary>Counts every attempt and answers from a script; an empty script answers 200.</summary>
    private sealed class ScriptedHandler(params Func<HttpResponseMessage>[] script)
        : HttpMessageHandler
    {
        private readonly Queue<Func<HttpResponseMessage>> _script = new(script);

        public int AttemptCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            AttemptCount++;
            return Task.FromResult(
                _script.TryDequeue(out Func<HttpResponseMessage>? next) switch
                {
                    true => next(),
                    false => new(HttpStatusCode.OK)
                    {
                        Content = new StringContent(
                            """{"data":{"is_sent":true,"message_id":"m1"}}""",
                            Encoding.UTF8,
                            "application/json"
                        ),
                    },
                }
            );
        }
    }

    public static TheoryData<Exception> LostAnswers =>
        [
            new HttpRequestException("The connection was closed before the answer came."),
            new TimeoutRejectedException("No answer in time."),
            new TaskCanceledException("The request timed out."),
        ];

    private static Func<HttpResponseMessage> Answer(HttpStatusCode status) => () => new(status);

    private static KickApiClient NewClient(HttpMessageHandler handler)
    {
        ServiceCollection services = new();
        services
            .AddHttpClient("kick")
            .ConfigurePrimaryHttpMessageHandler(() => handler)
            .AddKickResilienceHandler();
        ServiceProvider provider = services.BuildServiceProvider();
        return new(
            provider.GetRequiredService<IHttpClientFactory>(),
            NullLogger<KickApiClient>.Instance,
            Substitute.For<IProviderTokenRejections>()
        );
    }

    private static Task<Result<string>> SendLineAsync(HttpMessageHandler handler) =>
        NewClient(handler).SendMessageAsync("token", 12345, KickChatSender.Account, "hello");

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    public async Task A_chat_line_is_never_sent_again_after_a_server_error(HttpStatusCode status)
    {
        ScriptedHandler handler = new(Answer(status));

        Result<string> sent = await SendLineAsync(handler);

        handler.AttemptCount.Should().Be(1, "the first line may be in chat already");
        sent.ErrorCode.Should().Be("SERVICE_UNAVAILABLE");
    }

    [Theory]
    [MemberData(nameof(LostAnswers))]
    public async Task A_chat_line_is_never_sent_again_when_the_answer_is_lost(Exception failure)
    {
        ScriptedHandler handler = new(() => throw failure);

        Result<string> sent = await SendLineAsync(handler);

        handler.AttemptCount.Should().Be(1, "the first line may be in chat already");
        sent.ErrorCode.Should().Be("SERVICE_UNAVAILABLE");
    }

    [Fact]
    public async Task A_chat_line_that_kick_refused_for_its_rate_is_sent_after_the_wait()
    {
        ScriptedHandler handler = new(() =>
        {
            HttpResponseMessage response = new(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(1));
            return response;
        });

        Result<string> sent = await SendLineAsync(handler);

        handler.AttemptCount.Should().Be(2, "a 429 means the first line was not taken");
        sent.Value.Should().Be("m1");
    }

    [Fact]
    public async Task Another_call_is_tried_again_after_a_server_error()
    {
        ScriptedHandler handler = new(Answer(HttpStatusCode.ServiceUnavailable));

        Result deleted = await NewClient(handler).DeleteMessageAsync("token", "m-1");

        handler.AttemptCount.Should().Be(2);
        deleted.IsSuccess.Should().BeTrue(deleted.ErrorMessage);
    }

    [Fact]
    public async Task Another_call_is_tried_again_after_a_lost_connection()
    {
        ScriptedHandler handler = new(() => throw new HttpRequestException("Connection reset."));

        Result deleted = await NewClient(handler).DeleteMessageAsync("token", "m-1");

        handler.AttemptCount.Should().Be(2);
        deleted.IsSuccess.Should().BeTrue(deleted.ErrorMessage);
    }

    [Fact]
    public async Task Another_call_gives_up_after_two_more_tries_and_fails_as_a_result()
    {
        Func<HttpResponseMessage> down = Answer(HttpStatusCode.ServiceUnavailable);
        ScriptedHandler handler = new(down, down, down);

        Result deleted = await NewClient(handler).DeleteMessageAsync("token", "m-1");

        handler.AttemptCount.Should().Be(3);
        deleted.ErrorCode.Should().Be("SERVICE_UNAVAILABLE");
    }
}
