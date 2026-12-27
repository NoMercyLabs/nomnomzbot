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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Chat.Kick;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Tests.Integrations.Kick;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat.Kick;

/// <summary>
/// Who speaks in a Kick chat, proven on the request Kick gets: the token, the <c>type</c> and the channel.
/// A voice that cannot speak stays silent; no other name ever takes its place.
/// </summary>
public sealed class KickChatVoiceTests
{
    private const string StreamerAccount = "12345";
    private const string Sent = """{"data":{"is_sent":true,"message_id":"m-1"}}""";
    private static readonly Guid Owner = Guid.CreateVersion7();

    private readonly KickTokenProviderFixture _fixture = new();
    private readonly IBotChatSendRefusalReporter _refusals =
        Substitute.For<IBotChatSendRefusalReporter>();
    private readonly KickChatWire _wire = new();

    private KickChatPlatform Platform()
    {
        IHttpClientFactory http = Substitute.For<IHttpClientFactory>();
        http.CreateClient("kick").Returns(new HttpClient(_wire));
        KickApiClient client = new(
            http,
            NullLogger<KickApiClient>.Instance,
            Substitute.For<IProviderTokenRejections>()
        );
        return new(
            _fixture.Provider,
            client,
            _fixture.Db,
            _refusals,
            new(TimeProvider.System),
            new BotModerationMarks(TimeProvider.System),
            Substitute.For<ICurrentUserService>(),
            NullLogger<KickChatPlatform>.Instance
        );
    }

    private async Task<Guid> AddChannelAsync(string platform, string? choice)
    {
        Guid id = await _fixture.AddChannelAsync(platform, StreamerAccount, Owner);
        Channel channel = await _fixture.Db.Channels.SingleAsync(row => row.Id == id);
        channel.BotChoice = choice;
        await _fixture.Db.SaveChangesAsync();
        return id;
    }

    private async Task<Guid> AddConnectedKickAsync(string? choice)
    {
        Guid kick = await AddChannelAsync(AuthEnums.Platform.Kick, choice);
        await _fixture.ConnectStreamerAsync(kick, StreamerAccount, "streamer-token");
        return kick;
    }

    private void ShouldHaveSent(string token, string type, bool withChannel)
    {
        KickChatRequest request = _wire.Requests.Should().ContainSingle().Subject;
        request.Token.Should().Be(token);
        request.Body.Value<string>("type").Should().Be(type);
        request.Body.Value<string>("content").Should().Be("hello");
        request.Body.ContainsKey("broadcaster_user_id").Should().Be(withChannel);
        if (withChannel)
            request.Body.Value<string>("broadcaster_user_id").Should().Be(StreamerAccount);
    }

    [Fact]
    public async Task The_shared_bot_speaks_as_the_app_bot_on_the_streamers_token()
    {
        Guid kick = await AddConnectedKickAsync(AuthEnums.BotChoice.Shared);

        (await Platform().SendMessageAsync(kick, "hello")).Should().BeTrue();

        ShouldHaveSent("streamer-token", "bot", withChannel: false);
        await _refusals.Received(1).ReportDeliveredAsync(kick, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_own_bot_speaks_as_its_own_account_in_the_streamers_channel()
    {
        Guid kick = await AddConnectedKickAsync(AuthEnums.BotChoice.Shared);
        await _fixture.ConnectOwnBotAsync(kick, "777", "bot-token");

        (await Platform().SendMessageAsync(kick, "hello")).Should().BeTrue();

        ShouldHaveSent("bot-token", "user", withChannel: true);
    }

    [Fact]
    public async Task The_streamers_voice_speaks_as_the_streamers_account()
    {
        Guid kick = await AddConnectedKickAsync(AuthEnums.BotChoice.Streamer);

        (await Platform().SendMessageAsync(kick, "hello")).Should().BeTrue();

        ShouldHaveSent("streamer-token", "user", withChannel: true);
    }

    [Fact]
    public async Task A_kick_channel_without_a_choice_follows_the_main_channel()
    {
        await AddChannelAsync(AuthEnums.Platform.Twitch, AuthEnums.BotChoice.Shared);
        Guid kick = await AddConnectedKickAsync(choice: null);

        (await Platform().SendMessageAsync(kick, "hello")).Should().BeTrue();

        ShouldHaveSent("streamer-token", "bot", withChannel: false);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(null, AuthEnums.BotChoice.Own)]
    [InlineData(AuthEnums.BotChoice.Own, AuthEnums.BotChoice.Streamer)]
    public async Task Nobody_speaks_without_a_choice_that_works_on_kick(string? kick, string? main)
    {
        await AddChannelAsync(AuthEnums.Platform.Twitch, main);
        Guid kickId = await AddConnectedKickAsync(kick);

        (await Platform().SendMessageAsync(kickId, "hello")).Should().BeFalse();
        (await Platform().SendReplyAsync(kickId, "parent", "hello")).Should().BeFalse();

        _wire.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task A_line_as_the_streamer_never_goes_out_as_the_own_bot()
    {
        Guid kick = await AddConnectedKickAsync(AuthEnums.BotChoice.Shared);
        await _fixture.ConnectOwnBotAsync(kick, "777", "bot-token");

        (await Platform().SendMessageAsBroadcasterAsync(kick, "hello")).Should().BeTrue();

        ShouldHaveSent("streamer-token", "user", withChannel: true);
    }

    [Fact]
    public async Task A_refused_line_is_reported_and_not_sent_under_another_name()
    {
        Guid kick = await AddConnectedKickAsync(AuthEnums.BotChoice.Shared);
        _wire.Answer = (HttpStatusCode.Forbidden, "{}");

        (await Platform().SendMessageAsync(kick, "hello")).Should().BeFalse();

        _wire.Requests.Should().ContainSingle();
        await _refusals
            .Received(1)
            .ReportRefusedAsync(kick, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_refused_own_bot_is_reported_by_its_name_and_stays_the_only_voice()
    {
        Guid kick = await AddConnectedKickAsync(AuthEnums.BotChoice.Streamer);
        await _fixture.ConnectOwnBotAsync(kick, "777", "bot-token");
        _wire.Answer = (HttpStatusCode.Forbidden, "{}");

        (await Platform().SendMessageAsync(kick, "hello")).Should().BeFalse();

        ShouldHaveSent("bot-token", "user", withChannel: true);
        await _refusals.Received(1).ReportRefusedAsync(kick, "777", Arg.Any<CancellationToken>());
    }

    /// <summary>The router sends the streamer's voice through the broadcaster send.</summary>
    [Fact]
    public async Task A_refused_line_in_the_streamers_voice_is_reported_by_the_channel_name()
    {
        Guid kick = await AddConnectedKickAsync(AuthEnums.BotChoice.Streamer);
        _wire.Answer = (HttpStatusCode.Forbidden, "{}");

        (await Platform().SendMessageAsBroadcasterAsync(kick, "hello")).Should().BeFalse();

        await _refusals
            .Received(1)
            .ReportRefusedAsync(kick, $"kick-{StreamerAccount}", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_delivered_line_in_the_streamers_voice_is_reported()
    {
        Guid kick = await AddConnectedKickAsync(AuthEnums.BotChoice.Streamer);

        (await Platform().SendMessageAsBroadcasterAsync(kick, "hello")).Should().BeTrue();

        await _refusals.Received(1).ReportDeliveredAsync(kick, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task A_line_as_the_streamer_says_nothing_about_a_bot_that_speaks_here(
        HttpStatusCode status
    )
    {
        Guid kick = await AddConnectedKickAsync(AuthEnums.BotChoice.Shared);
        _wire.Answer = (status, Sent);

        await Platform().SendMessageAsBroadcasterAsync(kick, "hello");

        _wire.Requests.Should().ContainSingle();
        _refusals.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task An_own_bot_without_a_token_is_not_replaced_by_another_voice()
    {
        Guid kick = await AddConnectedKickAsync(AuthEnums.BotChoice.Shared);
        Guid bot = await _fixture.ConnectOwnBotAsync(kick, "777", "bot-token");
        _fixture.Db.IntegrationTokens.RemoveRange(
            await _fixture.Db.IntegrationTokens.Where(row => row.ConnectionId == bot).ToListAsync()
        );
        await _fixture.Db.SaveChangesAsync();

        (await Platform().SendMessageAsync(kick, "hello")).Should().BeFalse();

        _wire.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData(AuthEnums.BotChoice.Shared)]
    [InlineData(AuthEnums.BotChoice.Streamer)]
    public async Task Nothing_is_sent_without_the_streamers_token(string choice)
    {
        Guid kick = await AddChannelAsync(AuthEnums.Platform.Kick, choice);

        (await Platform().SendMessageAsync(kick, "hello")).Should().BeFalse();

        _wire.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task A_reply_uses_the_same_voice_and_keeps_its_parent()
    {
        Guid kick = await AddConnectedKickAsync(AuthEnums.BotChoice.Shared);

        (await Platform().SendReplyAsync(kick, "parent-9", "hello")).Should().BeTrue();

        ShouldHaveSent("streamer-token", "bot", withChannel: false);
        _wire.Requests[0].Body.Value<string>("reply_to_message_id").Should().Be("parent-9");
    }

    [Fact]
    public async Task Two_channels_never_share_a_voice()
    {
        const string otherAccount = "67890";
        Guid kick = await AddConnectedKickAsync(AuthEnums.BotChoice.Shared);
        await _fixture.ConnectOwnBotAsync(kick, "777", "bot-token");
        Guid other = await _fixture.AddChannelAsync(
            AuthEnums.Platform.Kick,
            otherAccount,
            Guid.CreateVersion7()
        );
        Channel otherChannel = await _fixture.Db.Channels.SingleAsync(row => row.Id == other);
        otherChannel.BotChoice = AuthEnums.BotChoice.Streamer;
        await _fixture.Db.SaveChangesAsync();
        await _fixture.ConnectStreamerAsync(other, otherAccount, "other-token");
        KickChatPlatform platform = Platform();

        (await platform.SendMessageAsync(kick, "hello")).Should().BeTrue();
        (await platform.SendMessageAsync(other, "hello")).Should().BeTrue();

        _wire.Requests.Select(request => request.Token).Should().Equal("bot-token", "other-token");
        _wire
            .Requests.Select(request => request.Body.Value<string>("broadcaster_user_id"))
            .Should()
            .Equal(StreamerAccount, otherAccount);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, Sent)]
    [InlineData(HttpStatusCode.Forbidden, "{}")]
    public async Task A_line_as_the_streamer_says_nothing_about_the_bot(
        HttpStatusCode code,
        string json
    )
    {
        Guid kick = await AddConnectedKickAsync(AuthEnums.BotChoice.Shared);
        _wire.Answer = (code, json);

        await Platform().SendMessageAsBroadcasterAsync(kick, "hello");

        _wire.Requests.Should().ContainSingle();
        _refusals.ReceivedCalls().Should().BeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "{}")]
    [InlineData(HttpStatusCode.OK, """{"data":{"is_sent":false,"message_id":""}}""")]
    public async Task A_failure_that_is_no_refusal_reports_nothing(HttpStatusCode code, string json)
    {
        Guid kick = await AddConnectedKickAsync(AuthEnums.BotChoice.Shared);
        _wire.Answer = (code, json);

        (await Platform().SendMessageAsync(kick, "hello")).Should().BeFalse();

        _refusals.ReceivedCalls().Should().BeEmpty();
    }

    private sealed record KickChatRequest(string? Token, JObject Body);

    private sealed class KickChatWire : HttpMessageHandler
    {
        public List<KickChatRequest> Requests { get; } = [];

        public (HttpStatusCode Code, string Json) Answer { get; set; } = (HttpStatusCode.OK, Sent);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            string body = await request.Content!.ReadAsStringAsync(cancellationToken);
            Requests.Add(new(request.Headers.Authorization?.Parameter, JObject.Parse(body)));
            return new(Answer.Code)
            {
                Content = new StringContent(Answer.Json, Encoding.UTF8, "application/json"),
            };
        }
    }
}
