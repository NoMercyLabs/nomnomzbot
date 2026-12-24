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

using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Contracts.Chat;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Platform.Eventing.Translators;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Platform.Eventing.Translators;
using NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// Who speaks in a Twitch chat is the choice of the streamer. Without a choice nothing is sent, the shared bot
/// speaks only where it was picked, and "my own account" sends every line as the streamer without the line ever
/// coming back as a command.
/// </summary>
public sealed class ChannelVoiceRoutingTests
{
    private static readonly Guid Tenant = Guid.Parse("0192c000-0000-7000-8000-0000000000a1");
    private const string StreamerAccountId = "streamer-77";
    private const string SharedBotAccountId = "shared-900";

    private readonly AuthDbContext _db = AuthTestBuilder.NewContext();
    private readonly IChatPlatform _twitch = Substitute.For<IChatPlatform>();
    private readonly List<string> _asBot = [];
    private readonly List<string> _asStreamer = [];

    public ChannelVoiceRoutingTests()
    {
        _twitch.Provider.Returns(AuthEnums.Platform.Twitch);
        _twitch
            .SendMessageAsync(Tenant, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true)
            .AndDoes(call => _asBot.Add(call.ArgAt<string>(1)));
        _twitch
            .SendReplyAsync(
                Tenant,
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(true)
            .AndDoes(call => _asBot.Add(call.ArgAt<string>(2)));
        _twitch
            .SendMessageAsBroadcasterAsync(Tenant, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true)
            .AndDoes(call => _asStreamer.Add(call.ArgAt<string>(1)));
    }

    [Theory]
    [InlineData("message")]
    [InlineData("reply")]
    [InlineData("as-streamer")]
    public async Task Nothing_is_sent_before_the_streamer_picked_who_speaks(string kind)
    {
        ChatPlatformRouter router = await RouterAsync(botChoice: null);

        bool sent = await SendAsync(router, kind, "hello");

        sent.Should().BeFalse();
        _asBot.Should().BeEmpty();
        _asStreamer.Should().BeEmpty();
    }

    [Theory]
    [InlineData("message")]
    [InlineData("reply")]
    public async Task The_picked_shared_bot_speaks_as_the_bot(string kind)
    {
        ChatPlatformRouter router = await RouterAsync("shared");

        bool sent = await SendAsync(router, kind, "hello");

        sent.Should().BeTrue();
        _asBot.Should().Equal(BotEmittedLine.Marker + "hello");
        _asStreamer.Should().BeEmpty();
    }

    [Theory]
    [InlineData("message")]
    [InlineData("reply")]
    public async Task The_own_account_choice_sends_every_line_as_the_streamer(string kind)
    {
        ChatPlatformRouter router = await RouterAsync("streamer", prefix: "*");

        bool sent = await SendAsync(router, kind, "hello");

        sent.Should().BeTrue();
        _asBot.Should().BeEmpty("the shared bot was not picked, also not when it is connected");
        _asStreamer.Should().Equal(BotEmittedLine.Marker + "*hello");
    }

    [Fact]
    public async Task An_own_bot_speaks_whatever_choice_was_stored_before()
    {
        ChatPlatformRouter router = await RouterAsync("streamer");
        BotAccount own = new()
        {
            Id = Guid.NewGuid(),
            IdentityType = AuthEnums.BotIdentityType.Custom,
            Platform = AuthEnums.Platform.Twitch,
            BotUserId = "501",
            BotUsername = "own_bot",
            IsActive = true,
        };
        _db.BotAccounts.Add(own);
        _db.ChannelBotAuthorizations.Add(
            new()
            {
                BroadcasterId = Tenant,
                BotAccountId = own.Id,
                AuthorizedAt = DateTime.UtcNow,
                IsActive = true,
            }
        );
        await _db.SaveChangesAsync();

        await router.SendMessageAsync(Tenant, "hello");

        _asBot.Should().Equal(BotEmittedLine.Marker + "hello");
        _asStreamer.Should().BeEmpty();
    }

    [Fact]
    public async Task A_line_sent_as_the_streamer_never_comes_back_as_a_command()
    {
        ChatPlatformRouter router = await RouterAsync("streamer");
        string words = string.Join(" ", Enumerable.Range(1, 160).Select(i => $"!word{i}"));

        await router.SendMessageAsync(Tenant, "!points give everyone 100");
        await router.SendReplyAsync(Tenant, "viewer-line-1", words);

        _asStreamer
            .Should()
            .HaveCountGreaterThan(2, "a long answer goes out in more than one line");
        CapturingEventBus bus = await ReadBackAsync(_asStreamer);
        bus.EventsOf<ChatMessageReceivedEvent>().Should().BeEmpty();
        bus.EventsOf<BotChatLineReceivedEvent>().Should().HaveCount(_asStreamer.Count);
    }

    [Fact]
    public async Task What_the_streamer_types_still_counts_as_a_command()
    {
        CapturingEventBus bus = await ReadBackAsync(["!points"]);

        bus.EventsOf<ChatMessageReceivedEvent>()
            .Should()
            .ContainSingle()
            .Which.Message.Should()
            .Be("!points");
    }

    private static Task<bool> SendAsync(ChatPlatformRouter router, string kind, string text) =>
        kind switch
        {
            "reply" => router.SendReplyAsync(Tenant, "viewer-line-1", text),
            "as-streamer" => router.SendMessageAsBroadcasterAsync(Tenant, text),
            _ => router.SendMessageAsync(Tenant, text),
        };

    private async Task<ChatPlatformRouter> RouterAsync(string? botChoice, string? prefix = null)
    {
        _db.Channels.Add(
            new()
            {
                Id = Tenant,
                OwnerUserId = Guid.NewGuid(),
                Provider = AuthEnums.Platform.Twitch,
                ExternalChannelId = StreamerAccountId,
                TwitchChannelId = StreamerAccountId,
                Name = "streamer",
                NameNormalized = "streamer",
                IsOnboarded = true,
                DeploymentMode = AuthEnums.DeploymentMode.Saas,
                BillingTierKey = "free",
                BotLinePrefix = prefix,
                BotChoice = botChoice,
            }
        );
        _db.BotAccounts.Add(
            new()
            {
                Id = Guid.NewGuid(),
                IdentityType = AuthEnums.BotIdentityType.Shared,
                Platform = AuthEnums.Platform.Twitch,
                BotUserId = SharedBotAccountId,
                BotUsername = "shared_bot",
                IsActive = true,
                ConnectionId = Guid.NewGuid(),
            }
        );
        await _db.SaveChangesAsync();
        return new(
            [_twitch],
            _db,
            new OutboundChatShaper(),
            new TokenBucketChatSendQueue(),
            [],
            NullLogger<ChatPlatformRouter>.Instance
        );
    }

    /// <summary>Feeds lines typed by the streamer account through the real ingest, as Twitch would.</summary>
    private static async Task<CapturingEventBus> ReadBackAsync(IReadOnlyList<string> lines)
    {
        using SelfEchoGuardDatabase guards = new();
        guards.AddChannel(Tenant, AuthEnums.Platform.Twitch, StreamerAccountId);
        guards.AddSharedBot(AuthEnums.Platform.Twitch, SharedBotAccountId);
        CapturingEventBus bus = new();
        ChannelChatMessageTranslator translator = new(
            bus,
            TimeProvider.System,
            Substitute.For<IChannelRegistry>(),
            guards.Guard,
            PassThroughChatColors.Create()
        );
        foreach (string line in lines)
        {
            JsonElement payload = JsonSerializer.SerializeToElement(
                new
                {
                    broadcaster_user_id = StreamerAccountId,
                    chatter_user_id = StreamerAccountId,
                    chatter_user_login = "streamer",
                    chatter_user_name = "Streamer",
                    message_id = Guid.NewGuid().ToString(),
                    message_type = "text",
                    message = new { text = line },
                    badges = Array.Empty<string>(),
                }
            );
            await translator.TranslateAsync(
                new()
                {
                    MessageId = Guid.NewGuid().ToString(),
                    MessageTimestamp = DateTimeOffset.UtcNow,
                    SubscriptionType = "channel.chat.message",
                    SubscriptionVersion = "1",
                    SubscriptionId = "test-subscription",
                    BroadcasterId = Tenant,
                    TwitchBroadcasterUserId = StreamerAccountId,
                    Event = payload,
                }
            );
        }

        return bus;
    }
}
