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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Stream;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Stream.PipelineActions;

/// <summary>A manual shoutout for a YouTube viewer takes the YouTube path: a YouTube chat line, no Twitch call.</summary>
public sealed class ShoutoutActionYouTubeTests
{
    private static readonly Guid Tenant = Guid.Parse("0192a000-0000-7000-8000-00000000c301");
    private const string TargetId = "UCfakeStreamer0000000001";

    private sealed class Rig
    {
        public required ICommandAction Action { get; init; }
        public required AuthDbContext Db { get; init; }
        public required ITwitchChatApi TwitchChat { get; init; }
        public required ITwitchUsersApi TwitchUsers { get; init; }
        public required IInboundOriginChatSender YouTubeChat { get; init; }
        public required ChannelContext ChannelCtx { get; init; }

        public Task<ActionResult> RunAsync(string target, string? platform) =>
            Action.ExecuteAsync(
                new PipelineExecutionContext
                {
                    BroadcasterId = Tenant,
                    TriggeredByUserId = "UCfakeMod00000000000003",
                    TriggeredByDisplayName = "mod",
                    TriggeredByPlatform = platform,
                    MessageId = "m1",
                    RawMessage = "!so " + target,
                    CancellationToken = CancellationToken.None,
                },
                new ActionDefinition
                {
                    Type = "shoutout",
                    Parameters = new() { ["user_id"] = JsonSerializer.SerializeToElement(target) },
                }
            );

        public IEnumerable<string> SentTexts =>
            YouTubeChat
                .ReceivedCalls()
                .Where(c => c.GetMethodInfo().Name == "SendMessageAsync")
                .Select(c => (string)c.GetArguments()[2]!);
    }

    private static async Task<Rig> BuildAsync()
    {
        FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Channels.Add(
            new()
            {
                Id = Guid.NewGuid(),
                Name = "FakeStreamer",
                NameNormalized = "fakestreamer",
                OwnerUserId = Guid.NewGuid(),
                Provider = AuthEnums.Platform.YouTube,
                ExternalChannelId = TargetId,
            }
        );
        await db.SaveChangesAsync();

        ChannelContext channelCtx = new()
        {
            BroadcasterId = Tenant,
            TwitchChannelId = "UCfakeHost000000000000",
            ChannelName = "host",
            IsLive = true,
        };
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.Get(Tenant).Returns(channelCtx);

        ITwitchChatApi twitchChat = Substitute.For<ITwitchChatApi>();
        ITwitchUsersApi twitchUsers = Substitute.For<ITwitchUsersApi>();
        IInboundOriginChatSender youTubeChat = Substitute.For<IInboundOriginChatSender>();
        youTubeChat
            .SendMessageAsync(
                Tenant,
                AuthEnums.Platform.YouTube,
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());

        YouTubeShoutoutSender youTube = new(
            db,
            youTubeChat,
            registry,
            clock,
            TestTemplateResolver.Create(clock)
        );
        ICommandAction action = ShoutoutTestFactory.Create(
            twitchChat,
            twitchUsers,
            registry,
            db,
            TestTemplateResolver.Create(clock),
            Substitute.For<ITtsDispatchService>(),
            clock,
            youTube: youTube
        );
        return new()
        {
            Action = action,
            Db = db,
            TwitchChat = twitchChat,
            TwitchUsers = twitchUsers,
            YouTubeChat = youTubeChat,
            ChannelCtx = channelCtx,
        };
    }

    [Fact]
    public async Task Channel_id_target_gets_a_youtube_chat_line_and_no_twitch_call()
    {
        Rig rig = await BuildAsync();

        ActionResult result = await rig.RunAsync(TargetId, AuthEnums.Platform.YouTube);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        // The dashboard endpoint reads the path from this prefix; any other wording is a 500 there.
        result.Output.Should().StartWith("shoutout sent");
        rig.SentTexts.Should()
            .ContainSingle()
            .Which.Should()
            .Be(
                "Go check out FakeStreamer! https://www.youtube.com/channel/"
                    + TargetId
                    + " Follow the channel to catch the next stream."
            );
        rig.TwitchChat.ReceivedCalls().Should().BeEmpty();
        rig.TwitchUsers.ReceivedCalls().Should().BeEmpty();
        rig.Db.ChannelEvents.Should()
            .ContainSingle(e => e.Type == "bot.shoutout.sent" && e.Data!.Contains(TargetId));
        rig.ChannelCtx.LastShoutoutPerUser.Should().ContainKey(TargetId);
        rig.ChannelCtx.LastGlobalShoutout.Should().NotBeNull();
    }

    [Fact]
    public async Task A_shoutout_on_the_twitch_channel_goes_to_the_streamers_own_youtube_channel()
    {
        Rig rig = await BuildAsync();
        Guid owner = Guid.NewGuid();
        Guid youTubeChannel = Guid.NewGuid();
        rig.Db.Channels.Add(
            new()
            {
                Id = Tenant,
                Name = "host",
                NameNormalized = "host",
                OwnerUserId = owner,
                Provider = AuthEnums.Platform.Twitch,
            }
        );
        rig.Db.Channels.Add(
            new()
            {
                Id = youTubeChannel,
                Name = "HostOnYouTube",
                NameNormalized = "hostonyoutube",
                OwnerUserId = owner,
                Provider = AuthEnums.Platform.YouTube,
                ExternalChannelId = "UCfakeHost000000000000",
            }
        );
        await rig.Db.SaveChangesAsync();
        rig.YouTubeChat.SendMessageAsync(
                youTubeChannel,
                AuthEnums.Platform.YouTube,
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());

        ActionResult result = await rig.RunAsync(TargetId, AuthEnums.Platform.Twitch);

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        rig.YouTubeChat.ReceivedCalls()
            .Should()
            .ContainSingle()
            .Which.GetArguments()[0]
            .Should()
            .Be(youTubeChannel);
        rig.Db.ChannelEvents.Should()
            .ContainSingle(e => e.Type == "bot.shoutout.sent" && e.ChannelId == youTubeChannel);
    }

    [Fact]
    public async Task Name_typed_in_youtube_chat_resolves_to_the_known_youtube_channel()
    {
        Rig rig = await BuildAsync();

        ActionResult result = await rig.RunAsync("@FakeStreamer", AuthEnums.Platform.YouTube);

        result.Succeeded.Should().BeTrue();
        rig.SentTexts.Should().ContainSingle().Which.Should().Contain(TargetId);
        rig.TwitchUsers.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Unknown_name_typed_in_youtube_chat_fails_without_a_twitch_lookup_by_name()
    {
        Rig rig = await BuildAsync();

        ActionResult result = await rig.RunAsync("nobodyknown", AuthEnums.Platform.YouTube);

        result.Succeeded.Should().BeFalse();
        rig.SentTexts.Should().BeEmpty();
        rig.TwitchChat.ReceivedCalls().Should().BeEmpty();
    }
}
