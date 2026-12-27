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
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Api.Tests.Authentication;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.MediaShare.Services;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.MediaShare.Entities;
using NomNomzBot.Domain.MediaShare.Events;
using NomNomzBot.Infrastructure.Content.Identity;
using NomNomzBot.Infrastructure.MediaShare.Playback;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// The player route over the real sign-in, roles, queue and player: a Moderator (<c>media:moderate</c>, no
/// <c>pipelines:write</c>) drives the player of their own channel, a viewer is refused.
/// </summary>
public sealed class MediaSharePlayerCommandRouteTests : IAsyncLifetime
{
    private static readonly Guid Owner = Guid.Parse("019f2d00-4444-7000-8000-000000000001");
    private static readonly Guid Moderator = Guid.Parse("019f2d00-4444-7000-8000-000000000002");
    private static readonly Guid Viewer = Guid.Parse("019f2d00-4444-7000-8000-000000000003");
    private static readonly Guid OtherOwner = Guid.Parse("019f2d00-4444-7000-8000-000000000004");
    private static readonly Guid ChannelId = Guid.Parse("019f2d00-4444-7000-8000-000000000005");
    private static readonly Guid OtherChannel = Guid.Parse("019f2d00-4444-7000-8000-000000000006");

    private ActAsTestHost _host = null!;

    public async Task InitializeAsync()
    {
        _host = await ActAsTestHost.StartAsync(
            Guid.Empty,
            services =>
            {
                services.AddSingleton<IMediaPlayerStateStore, MediaPlayerStateStore>();
                services.AddSingleton(Substitute.For<IMediaSourceResolver>());
                services.AddSingleton(Substitute.For<ICurrencyAccountService>());
                services.AddSingleton(Substitute.For<ILockdownService>());
            }
        );
        await _host.SeedAsync(SeedChannelsAsync);
    }

    public async Task DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task A_moderator_plays_an_item_now_and_the_item_on_stream_makes_room()
    {
        Guid onStream = await SeedItemAsync(ChannelId, MediaShareStatus.Playing);
        Guid first = await SeedItemAsync(ChannelId, MediaShareStatus.Approved, 1);
        Guid wanted = await SeedItemAsync(ChannelId, MediaShareStatus.Approved, 2);

        HttpResponseMessage response = await SendAsync(
            Moderator,
            new { command = "play_now", requestId = wanted }
        );

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonNode state = JsonNode.Parse(await response.Content.ReadAsStringAsync())!["data"]!;
        state["state"]!.GetValue<string>().Should().Be("playing");
        state["title"]!.GetValue<string>().Should().Be("Clever clip");
        (await StatusOfAsync(wanted)).Should().Be(MediaShareStatus.Playing);
        (await StatusOfAsync(onStream)).Should().Be(MediaShareStatus.Skipped);
        (await StatusOfAsync(first)).Should().Be(MediaShareStatus.Approved);
        await ReceivedCommandAsync("load", wanted);
    }

    [Theory]
    [InlineData("pause", null, null)]
    [InlineData("seek", 12, null)]
    [InlineData("volume", null, 40)]
    public async Task A_moderator_command_reaches_the_overlay_with_its_value(
        string command,
        int? positionSeconds,
        int? volume
    )
    {
        HttpResponseMessage response = await SendAsync(
            Moderator,
            new
            {
                command,
                positionSeconds,
                volume,
            }
        );

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        await ReceivedCommandAsync(command, null, positionSeconds, volume);
    }

    [Fact]
    public async Task A_moderator_stops_the_player_and_the_item_counts_as_played()
    {
        Guid onStream = await SeedItemAsync(ChannelId, MediaShareStatus.Playing);

        HttpResponseMessage response = await SendAsync(Moderator, new { command = "stop" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await StatusOfAsync(onStream)).Should().Be(MediaShareStatus.Played);
        await ReceivedCommandAsync("stop");
    }

    [Fact]
    public async Task A_viewer_without_media_moderate_is_refused_and_the_item_stays_queued()
    {
        Guid item = await SeedItemAsync(ChannelId, MediaShareStatus.Approved, 1);

        HttpResponseMessage response = await SendAsync(
            Viewer,
            new { command = "play_now", requestId = item }
        );

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        JsonNode body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        body["action"]!.GetValue<string>().Should().Be("media:moderate");
        (await StatusOfAsync(item)).Should().Be(MediaShareStatus.Approved);
    }

    [Theory]
    [InlineData("play_now", MediaShareStatus.Approved)]
    [InlineData("replay", MediaShareStatus.Played)]
    public async Task An_item_of_another_channel_is_not_found_and_stays_as_it_is(
        string command,
        string status
    )
    {
        Guid foreign = await SeedItemAsync(OtherChannel, status, 1);

        HttpResponseMessage response = await SendAsync(
            Moderator,
            new { command, requestId = foreign }
        );

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).Should().Contain("Media request not found.");
        (await StatusOfAsync(foreign)).Should().Be(status);
    }

    [Theory]
    [InlineData("explode")]
    [InlineData("skip")]
    public async Task A_command_outside_the_list_is_refused_and_the_answer_names_the_list(
        string command
    )
    {
        Guid onStream = await SeedItemAsync(ChannelId, MediaShareStatus.Playing);

        HttpResponseMessage response = await SendAsync(Moderator, new { command });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync())
            .Should()
            .Contain("play_now, replay, play, pause, stop, seek, volume");
        (await StatusOfAsync(onStream)).Should().Be(MediaShareStatus.Playing);
    }

    private async Task<HttpResponseMessage> SendAsync(Guid caller, object body)
    {
        string bearerToken = (await _host.LoginAsync(caller, ChannelId)).AccessToken;
        using HttpRequestMessage request = new(
            HttpMethod.Post,
            "/api/v1/media-share/player/command"
        );
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        request.Headers.Add("X-Channel-Id", ChannelId.ToString());
        request.Content = JsonContent.Create(body);
        return await _host.Client.SendAsync(request);
    }

    private Task ReceivedCommandAsync(
        string command,
        Guid? requestId = null,
        int? positionSeconds = null,
        int? volume = null
    ) =>
        _host
            .EventBus.Received(1)
            .PublishAsync(
                Arg.Is<MediaPlayerCommandIssuedEvent>(sent =>
                    sent.BroadcasterId == ChannelId
                    && sent.Command == command
                    && sent.RequestId == requestId
                    && sent.PositionSeconds == positionSeconds
                    && sent.Volume == volume
                ),
                Arg.Any<CancellationToken>()
            );

    private Task<string> StatusOfAsync(Guid id) =>
        _host.ReadAsync(db =>
            db.MediaShareRequests.IgnoreQueryFilters()
                .Where(row => row.Id == id)
                .Select(row => row.Status)
                .SingleAsync()
        );

    private async Task<Guid> SeedItemAsync(Guid channelId, string status, int? position = null)
    {
        Guid id = Guid.CreateVersion7();
        await _host.SeedAsync(db =>
        {
            db.MediaShareRequests.Add(
                new()
                {
                    Id = id,
                    BroadcasterId = channelId,
                    RequesterUserId = Viewer,
                    RequesterTwitchUserId = "hash",
                    SourceType = MediaShareSourceType.TwitchClip,
                    SourceUrl = "https://clips.twitch.tv/CleverClipSlug",
                    MediaRef = "CleverClipSlug",
                    Title = "Clever clip",
                    DurationSeconds = 30,
                    Status = status,
                    QueuePosition = position,
                    RequestedAt = new(2026, 7, 11, 11, 0, 0, DateTimeKind.Utc),
                }
            );
            return Task.CompletedTask;
        });
        return id;
    }

    private static async Task SeedChannelsAsync(AppDbContext db)
    {
        db.Users.AddRange(
            User(Owner, "owner"),
            User(Moderator, "moderator"),
            User(Viewer, "viewer"),
            User(OtherOwner, "other_owner")
        );
        db.Channels.AddRange(
            Channel(ChannelId, Owner, "owner"),
            Channel(OtherChannel, OtherOwner, "other_owner")
        );
        db.ChannelMemberships.Add(
            new()
            {
                BroadcasterId = ChannelId,
                UserId = Moderator,
                ManagementRole = ManagementRole.Moderator,
                LevelValue = 10,
                Source = MembershipSource.TwitchBadge,
                GrantedAt = DateTime.UtcNow,
            }
        );
        await new ActionDefinitionSeeder(db).SeedAsync();
    }

    private static Channel Channel(Guid id, Guid ownerId, string name) =>
        new()
        {
            Id = id,
            OwnerUserId = ownerId,
            Name = name,
            NameNormalized = name,
            TwitchChannelId = id.ToString("N")[^10..],
            ExternalChannelId = id.ToString("N")[^12..],
            IsOnboarded = true,
        };

    private static User User(Guid id, string username) =>
        new()
        {
            Id = id,
            TwitchUserId = id.ToString("N")[^10..],
            Username = username,
            UsernameNormalized = username,
            DisplayName = username,
            Color = "#1E90FF",
        };
}
