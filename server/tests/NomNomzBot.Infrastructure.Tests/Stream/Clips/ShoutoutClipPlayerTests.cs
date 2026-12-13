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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Infrastructure.Stream.Clips;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Stream.Clips;

public sealed class ShoutoutClipPlayerTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000c161");
    private static readonly Guid WidgetId = Guid.Parse("0192a000-0000-7000-8000-00000000c162");

    private sealed class Rig
    {
        public required ShoutoutClipPlayer Sut { get; init; }
        public required IWidgetEventNotifier Notifier { get; init; }
        public required ITwitchClipsApi Clips { get; init; }
    }

    private static TwitchUser Target() =>
        new(
            Id: "tw-t161",
            Login: "targetone",
            DisplayName: "TargetOne",
            Type: "",
            BroadcasterType: "",
            Description: "",
            ProfileImageUrl: "",
            OfflineImageUrl: "",
            ViewCount: 0,
            CreatedAt: DateTimeOffset.UnixEpoch
        );

    private static TwitchClip Clip(string id, string title, string creator) =>
        new(
            Id: id,
            Url: $"https://clips.twitch.tv/{id}",
            EmbedUrl: $"https://clips.twitch.tv/embed?clip={id}",
            BroadcasterId: "tw-t161",
            BroadcasterName: "TargetOne",
            CreatorId: "tw-cr1",
            CreatorName: creator,
            VideoId: "",
            GameId: "",
            Language: "en",
            Title: title,
            ViewCount: 5,
            CreatedAt: DateTimeOffset.UnixEpoch,
            ThumbnailUrl: "",
            Duration: 30,
            VodOffset: null,
            IsFeatured: false
        );

    private static WidgetDetail Widget(bool attached) =>
        new(
            WidgetId,
            "Shoutout clip",
            null,
            "vue",
            "",
            true,
            null,
            null,
            null,
            [],
            [],
            null,
            null,
            DateTime.UnixEpoch,
            DateTime.UnixEpoch,
            false,
            attached,
            false
        );

    private static Rig Build(bool attached, IReadOnlyList<TwitchClip> clips, bool readFails = false)
    {
        IWidgetService widgets = Substitute.For<IWidgetService>();
        widgets
            .FindInstalledAsync(
                Channel.ToString(),
                ShoutoutClipPlayer.WidgetKey,
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(Widget(attached)));
        ITwitchClipsApi api = Substitute.For<ITwitchClipsApi>();
        api.GetClipsByTwitchBroadcasterAsync(
                "tw-t161",
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ =>
                readFails switch
                {
                    true => Result.Failure<TwitchPage<TwitchClip>>("down", "TWITCH_DOWN"),
                    false => Result.Success(new TwitchPage<TwitchClip>(clips, null, 0)),
                }
            );
        IWidgetEventNotifier notifier = Substitute.For<IWidgetEventNotifier>();
        return new()
        {
            Sut = new(
                widgets,
                api,
                notifier,
                new Random(7),
                NullLogger<ShoutoutClipPlayer>.Instance
            ),
            Notifier = notifier,
            Clips = api,
        };
    }

    [Fact]
    public async Task With_the_overlay_attached_a_clip_of_the_target_is_sent_to_the_widget_with_its_creator()
    {
        Rig rig = Build(true, [Clip("clip-a", "Big play", "viewerone")]);

        Result<ShoutoutClip> played = await rig.Sut.PlayAsync(Channel, Target(), default);

        played.IsSuccess.Should().BeTrue();
        played.Value.ClipId.Should().Be("clip-a");
        await rig
            .Notifier.Received(1)
            .SendWidgetEventAsync(
                Channel,
                WidgetId,
                ShoutoutClipPlayer.EventType,
                Arg.Is<ShoutoutClipPayload>(p =>
                    p.ClipId == "clip-a"
                    && p.Title == "Big play"
                    && p.CreatorName == "viewerone"
                    && p.BroadcasterName == "TargetOne"
                    && p.EmbedUrl == "https://clips.twitch.tv/embed?clip=clip-a"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task The_clip_is_one_of_the_clips_the_target_has()
    {
        Rig rig = Build(true, [Clip("clip-a", "A", "x"), Clip("clip-b", "B", "y")]);

        Result<ShoutoutClip> played = await rig.Sut.PlayAsync(Channel, Target(), default);

        played.Value.ClipId.Should().BeOneOf("clip-a", "clip-b");
    }

    [Fact]
    public async Task Without_an_attached_overlay_nothing_is_sent_and_no_clip_is_read()
    {
        Rig rig = Build(false, [Clip("clip-a", "Big play", "viewerone")]);

        Result<ShoutoutClip> played = await rig.Sut.PlayAsync(Channel, Target(), default);

        played.IsFailure.Should().BeTrue();
        played.ErrorCode.Should().Be(ShoutoutClipPlayer.OverlayAbsent);
        await rig
            .Notifier.DidNotReceiveWithAnyArgs()
            .SendWidgetEventAsync(default, default, default!, default, default);
        await rig
            .Clips.DidNotReceiveWithAnyArgs()
            .GetClipsByTwitchBroadcasterAsync(default!, default!, default);
    }

    [Fact]
    public async Task A_target_with_no_clips_sends_nothing()
    {
        Rig rig = Build(true, []);

        Result<ShoutoutClip> played = await rig.Sut.PlayAsync(Channel, Target(), default);

        played.ErrorCode.Should().Be(ShoutoutClipPlayer.NoClips);
        await rig
            .Notifier.DidNotReceiveWithAnyArgs()
            .SendWidgetEventAsync(default, default, default!, default, default);
    }

    [Fact]
    public async Task A_failed_clip_read_sends_nothing_and_reports_the_failure()
    {
        Rig rig = Build(true, [Clip("clip-a", "Big play", "viewerone")], readFails: true);

        Result<ShoutoutClip> played = await rig.Sut.PlayAsync(Channel, Target(), default);

        played.ErrorCode.Should().Be("TWITCH_DOWN");
        await rig
            .Notifier.DidNotReceiveWithAnyArgs()
            .SendWidgetEventAsync(default, default, default!, default, default);
    }

    [Fact]
    public async Task IsAvailable_follows_the_overlay_presence()
    {
        Rig attached = Build(true, []);
        Rig absent = Build(false, []);

        (await attached.Sut.IsAvailableAsync(Channel, default)).Should().BeTrue();
        (await absent.Sut.IsAvailableAsync(Channel, default)).Should().BeFalse();
    }
}
