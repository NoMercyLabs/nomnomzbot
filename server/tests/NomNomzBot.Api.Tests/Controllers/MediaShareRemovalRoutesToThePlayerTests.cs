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

using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.MediaShare.Dtos;
using NomNomzBot.Application.MediaShare.Services;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>A moderator's skip and reject go through the player service, so a playing item leaves the stream.</summary>
public sealed class MediaShareRemovalRoutesToThePlayerTests
{
    private static readonly Guid Channel = Guid.Parse("019f2d00-3333-7000-8000-000000000001");
    private static readonly Guid Moderator = Guid.Parse("019f2d00-3333-7000-8000-000000000002");
    private static readonly Guid Item = Guid.Parse("019f2d00-3333-7000-8000-000000000003");

    private static MediaShareRequestDto Removed() =>
        new(
            Item,
            Moderator,
            "Alice",
            null,
            "twitch_clip",
            "https://clips.twitch.tv/CleverClipSlug",
            "CleverClipSlug",
            null,
            30,
            null,
            "skipped",
            null,
            new DateTime(2026, 7, 11, 12, 0, 0, DateTimeKind.Utc)
        );

    private static (MediaShareController Controller, IMediaSharePlaybackService Playback) Build()
    {
        ICurrentTenantService tenant = Substitute.For<ICurrentTenantService>();
        tenant.BroadcasterId.Returns(Channel);
        ICurrentUserService user = Substitute.For<ICurrentUserService>();
        user.UserId.Returns(Moderator.ToString());
        IMediaSharePlaybackService playback = Substitute.For<IMediaSharePlaybackService>();
        Result<MediaShareRequestDto> removed = Result.Success(Removed());
        playback.SkipItemAsync(Channel, Item, CancellationToken.None).Returns(removed);
        playback.RejectItemAsync(Channel, Item, Moderator, CancellationToken.None).Returns(removed);
        MediaShareController controller = new(
            Substitute.For<IMediaShareService>(),
            playback,
            tenant,
            user
        );
        return (controller, playback);
    }

    [Fact]
    public async Task Skip_GoesThroughThePlayer()
    {
        (MediaShareController controller, IMediaSharePlaybackService playback) = Build();

        await controller.Skip(Item, CancellationToken.None);

        await playback.Received(1).SkipItemAsync(Channel, Item, CancellationToken.None);
    }

    [Fact]
    public async Task Reject_GoesThroughThePlayer_AsTheActingModerator()
    {
        (MediaShareController controller, IMediaSharePlaybackService playback) = Build();

        await controller.Reject(Item, CancellationToken.None);

        await playback
            .Received(1)
            .RejectItemAsync(Channel, Item, Moderator, CancellationToken.None);
    }
}
