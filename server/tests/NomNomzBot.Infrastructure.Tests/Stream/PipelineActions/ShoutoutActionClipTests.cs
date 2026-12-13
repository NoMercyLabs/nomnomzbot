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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Stream;
using NomNomzBot.Infrastructure.Stream.Clips;
using NomNomzBot.Infrastructure.Stream.PipelineActions;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Stream.PipelineActions;

/// <summary>The shoutout step's <c>clip</c> option: a clip of the target plays on the overlay, the shoutout runs as ever.</summary>
public sealed class ShoutoutActionClipTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000c163");
    private const string TargetId = "163163";

    private sealed class Rig
    {
        public required ShoutoutAction Sut { get; init; }
        public required ITwitchChatApi Chat { get; init; }
        public required IShoutoutClipPlayer Player { get; init; }
        public required IShoutoutQueue Queue { get; init; }
    }

    private static TwitchUser Target() =>
        new(
            Id: TargetId,
            Login: "targetthree",
            DisplayName: "TargetThree",
            Type: "",
            BroadcasterType: "",
            Description: "",
            ProfileImageUrl: "",
            OfflineImageUrl: "",
            ViewCount: 0,
            CreatedAt: DateTimeOffset.UnixEpoch
        );

    private static Rig Build(bool overlayPresent, bool nativeRateLimited = false)
    {
        ITwitchChatApi chat = Substitute.For<ITwitchChatApi>();
        chat.SendShoutoutAsync(Channel, TargetId, Arg.Any<CancellationToken>())
            .Returns(_ =>
                nativeRateLimited switch
                {
                    true => Result.Failure("429", TwitchErrorCodes.RateLimited),
                    false => Result.Success(),
                }
            );
        chat.SendAnnouncementAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        ITwitchUsersApi users = Substitute.For<ITwitchUsersApi>();
        users
            .GetUsersByIdsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TwitchUser>>([Target()]));
        IShoutoutClipPlayer player = Substitute.For<IShoutoutClipPlayer>();
        player
            .PlayAsync(Channel, Arg.Any<TwitchUser>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
                overlayPresent switch
                {
                    true => Result.Success(new ShoutoutClip("clip-a", "Big play", "viewerone")),
                    false => Result.Failure<ShoutoutClip>(
                        "no overlay",
                        ShoutoutClipPlayer.OverlayAbsent
                    ),
                }
            );
        IShoutoutQueue queue = new ShoutoutQueue();
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Channels.Add(
            new()
            {
                Id = Channel,
                Name = "streamerthree",
                NameNormalized = "streamerthree",
                OwnerUserId = Guid.NewGuid(),
            }
        );
        db.SaveChanges();
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry
            .Get(Channel)
            .Returns(
                new ChannelContext
                {
                    BroadcasterId = Channel,
                    TwitchChannelId = "tw-channel",
                    ChannelName = "streamerthree",
                }
            );
        ShoutoutAction sut = ShoutoutTestFactory.Create(
            chat,
            users,
            registry,
            db,
            TestTemplateResolver.Create(),
            Substitute.For<ITtsDispatchService>(),
            TimeProvider.System,
            queue,
            clipPlayer: player
        );
        return new()
        {
            Sut = sut,
            Chat = chat,
            Player = player,
            Queue = queue,
        };
    }

    private static PipelineExecutionContext Ctx() =>
        new()
        {
            BroadcasterId = Channel,
            TriggeredByUserId = "tw-1",
            TriggeredByDisplayName = "Viewer",
            MessageId = "m1",
            RawMessage = "!soclip targetthree",
        };

    private static ActionDefinition Step(bool clip) =>
        new()
        {
            Type = "shoutout",
            Parameters = new()
            {
                ["user_id"] = JsonSerializer.SerializeToElement(TargetId),
                ["clip"] = JsonSerializer.SerializeToElement(clip),
            },
        };

    [Fact]
    public async Task A_clip_shoutout_with_the_overlay_present_plays_a_clip_of_the_target_and_runs_the_shoutout()
    {
        Rig rig = Build(overlayPresent: true);

        ActionResult result = await rig.Sut.ExecuteAsync(Ctx(), Step(clip: true));

        result.Succeeded.Should().BeTrue();
        await rig
            .Player.Received(1)
            .PlayAsync(
                Channel,
                Arg.Is<TwitchUser>(t => t.Id == TargetId),
                Arg.Any<CancellationToken>()
            );
        await rig
            .Chat.Received(1)
            .SendShoutoutAsync(Channel, TargetId, Arg.Any<CancellationToken>());
        await rig
            .Chat.Received(1)
            .SendAnnouncementAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_clip_shoutout_without_the_overlay_runs_the_plain_shoutout()
    {
        Rig rig = Build(overlayPresent: false);

        ActionResult result = await rig.Sut.ExecuteAsync(Ctx(), Step(clip: true));

        result.Succeeded.Should().BeTrue();
        await rig
            .Chat.Received(1)
            .SendShoutoutAsync(Channel, TargetId, Arg.Any<CancellationToken>());
        await rig
            .Chat.Received(1)
            .SendAnnouncementAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_plain_shoutout_never_asks_for_a_clip()
    {
        Rig rig = Build(overlayPresent: true);

        await rig.Sut.ExecuteAsync(Ctx(), Step(clip: false));

        await rig.Player.DidNotReceiveWithAnyArgs().PlayAsync(default, default!, default);
    }

    [Fact]
    public async Task A_rate_limited_clip_shoutout_queues_the_shoutout_like_a_plain_one()
    {
        Rig rig = Build(overlayPresent: true, nativeRateLimited: true);

        ActionResult result = await rig.Sut.ExecuteAsync(Ctx(), Step(clip: true));

        result.Output.Should().Be("queued (rate limit)");
        rig.Queue.Peek(Channel)!.Target.Id.Should().Be(TargetId);
        await rig.Chat.DidNotReceiveWithAnyArgs().SendAnnouncementAsync(default, default!, default);
    }
}
