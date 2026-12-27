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

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Chat;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Tests.Integrations.Kick;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat.Kick;

/// <summary>
/// The router asks the Kick rules who speaks on Kick, and the visible bot-line prefix is only on a line that
/// goes out as the streamer.
/// </summary>
public sealed class KickVoiceRoutingTests
{
    private const string StreamerAccount = "12345";
    private const string Prefixed = BotEmittedLine.Marker + "*hello";
    private const string Plain = BotEmittedLine.Marker + "hello";
    private static readonly Guid Owner = Guid.CreateVersion7();

    private readonly KickTokenProviderFixture _fixture = new();
    private readonly List<string> _kickAsBot = [];
    private readonly List<string> _kickAsStreamer = [];
    private readonly List<string> _twitchAsStreamer = [];
    private readonly ChatPlatformRouter _router;

    public KickVoiceRoutingTests()
    {
        _router = new(
            [
                Platform(AuthEnums.Platform.Kick, _kickAsBot, _kickAsStreamer),
                Platform(AuthEnums.Platform.Twitch, [], _twitchAsStreamer),
            ],
            _fixture.Db,
            new OutboundChatShaper(),
            new TokenBucketChatSendQueue(),
            [],
            NullLogger<ChatPlatformRouter>.Instance
        );
    }

    [Fact]
    public async Task The_streamers_voice_sends_as_the_streamer_with_the_prefix()
    {
        Guid kick = await AddAsync(AuthEnums.Platform.Kick, AuthEnums.BotChoice.Streamer);

        (await _router.SendMessageAsync(kick, "hello")).Should().BeTrue();

        _kickAsStreamer.Should().Equal(Prefixed);
        _kickAsBot.Should().BeEmpty();
    }

    [Fact]
    public async Task The_shared_bot_sends_as_the_bot_without_the_prefix()
    {
        Guid kick = await AddAsync(AuthEnums.Platform.Kick, AuthEnums.BotChoice.Shared);

        (await _router.SendMessageAsync(kick, "hello")).Should().BeTrue();

        _kickAsBot.Should().Equal(Plain);
        _kickAsStreamer.Should().BeEmpty();
    }

    [Fact]
    public async Task A_connected_kick_bot_speaks_without_the_prefix_whatever_was_stored()
    {
        Guid kick = await AddAsync(AuthEnums.Platform.Kick, AuthEnums.BotChoice.Streamer);
        await _fixture.ConnectOwnBotAsync(kick, "777", "bot-token");

        (await _router.SendMessageAsync(kick, "hello")).Should().BeTrue();

        _kickAsBot.Should().Equal(Plain);
        _kickAsStreamer.Should().BeEmpty();
    }

    [Fact]
    public async Task Nothing_goes_to_kick_before_the_streamer_chose()
    {
        Guid kick = await AddAsync(AuthEnums.Platform.Kick, choice: null);

        (await _router.SendMessageAsync(kick, "hello")).Should().BeFalse();
        (await _router.SendReplyAsync(kick, "parent", "hello")).Should().BeFalse();

        _kickAsBot.Should().BeEmpty();
        _kickAsStreamer.Should().BeEmpty();
    }

    [Fact]
    public async Task One_channel_on_two_platforms_keeps_a_prefix_per_platform()
    {
        Guid channel = await AddAsync(AuthEnums.Platform.Twitch, AuthEnums.BotChoice.Streamer);
        await _fixture.ConnectOwnBotAsync(channel, "777", "bot-token");

        Result twitch = await _router.SendMessageAsync(channel, AuthEnums.Platform.Twitch, "hello");
        Result kick = await _router.SendMessageAsync(channel, AuthEnums.Platform.Kick, "hello");

        twitch.IsSuccess.Should().BeTrue();
        kick.IsSuccess.Should().BeTrue();
        _twitchAsStreamer.Should().Equal(Prefixed);
        _kickAsBot.Should().Equal(Plain);
    }

    private async Task<Guid> AddAsync(string platform, string? choice)
    {
        Guid id = await _fixture.AddChannelAsync(platform, StreamerAccount, Owner);
        Channel channel = await _fixture.Db.Channels.SingleAsync(row => row.Id == id);
        channel.BotChoice = choice;
        channel.BotLinePrefix = "*";
        channel.IsOnboarded = true;
        await _fixture.Db.SaveChangesAsync();
        return id;
    }

    private static IChatPlatform Platform(
        string provider,
        List<string> asBot,
        List<string> asStreamer
    )
    {
        IChatPlatform platform = Substitute.For<IChatPlatform>();
        platform.Provider.Returns(provider);
        platform
            .SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true)
            .AndDoes(call => asBot.Add(call.ArgAt<string>(1)));
        platform
            .SendReplyAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(true)
            .AndDoes(call => asBot.Add(call.ArgAt<string>(2)));
        platform
            .SendMessageAsBroadcasterAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(true)
            .AndDoes(call => asStreamer.Add(call.ArgAt<string>(1)));
        return platform;
    }
}
