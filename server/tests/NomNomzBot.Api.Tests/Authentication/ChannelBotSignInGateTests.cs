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
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Authentication;

/// <summary>
/// Which account speaks in a channel is the broadcaster's decision, on the device sign-in as much as on the
/// browser sign-in: an Editor is refused on both device endpoints.
/// </summary>
public sealed class ChannelBotSignInGateTests : IAsyncLifetime
{
    private static readonly Guid Admin = Guid.Parse("0192b000-0000-7000-8000-000000001811");
    private static readonly Guid Owner = Guid.Parse("0192b000-0000-7000-8000-000000001812");
    private static readonly Guid Editor = Guid.Parse("0192b000-0000-7000-8000-000000001813");
    private static readonly Guid OwnChannel = Guid.Parse("0192b000-0000-7000-8000-000000001814");

    private ActAsTestHost _host = null!;

    public async Task InitializeAsync()
    {
        // Only the gate is under test here; ChannelBotSetupServiceTests covers the answer itself.
        IChannelBotSetupService setup = Substitute.For<IChannelBotSetupService>();
        setup
            .GetAsync(OwnChannel, Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new ChannelBotSetupDto(
                        Choice: null,
                        OwnBotAllowed: true,
                        SharedBot: null,
                        SpeakingBot: null,
                        IsModerator: null,
                        OwnAccount: null,
                        OwnAccountCanChat: true
                    )
                )
            );
        _host = await ActAsTestHost.StartAsync(Admin, services => services.AddSingleton(setup));
        await _host.SeedAsync(SeedAsync);
    }

    public async Task DisposeAsync() => await _host.DisposeAsync();

    [Theory]
    [InlineData("device")]
    [InlineData("device/poll")]
    public async Task An_editor_may_not_sign_a_bot_in_for_the_channel(string step)
    {
        string path = $"/api/v1/auth/twitch/channels/{OwnChannel}/bot/{step}";

        (await SendAsync(Editor, HttpMethod.Post, path)).Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync(Owner, HttpMethod.Post, path)).Should().NotBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_owner_reads_who_speaks_and_an_editor_may_not_speak_as_the_bot()
    {
        string path = $"/api/v1/channels/{OwnChannel}/bot";

        (await SendAsync(Owner, HttpMethod.Get, $"{path}/setup")).Should().Be(HttpStatusCode.OK);
        (await SendAsync(Editor, HttpMethod.Post, $"{path}/hello"))
            .Should()
            .Be(HttpStatusCode.Forbidden);
    }

    private async Task<HttpStatusCode> SendAsync(Guid user, HttpMethod method, string path)
    {
        string token = (await _host.LoginAsync(user, OwnChannel)).AccessToken;
        using HttpRequestMessage request = new(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("Origin", "http://localhost");
        if (method == HttpMethod.Post)
            request.Content = JsonContent.Create(new { deviceCode = "DEV-1" });
        using HttpResponseMessage response = await _host.Client.SendAsync(request);
        return response.StatusCode;
    }

    private static Task SeedAsync(AppDbContext db)
    {
        db.Users.AddRange(
            User(Admin, "platform_admin"),
            User(Owner, "channel_owner"),
            User(Editor, "channel_editor")
        );
        db.Channels.Add(
            new()
            {
                Id = OwnChannel,
                OwnerUserId = Owner,
                Name = "channel_owner",
                NameNormalized = "channel_owner",
                TwitchChannelId = "1812",
                ExternalChannelId = "1812",
                IsOnboarded = true,
            }
        );
        db.ChannelMemberships.Add(
            new()
            {
                BroadcasterId = OwnChannel,
                UserId = Editor,
                ManagementRole = ManagementRole.Editor,
                LevelValue = 30,
                Source = MembershipSource.HelixEditors,
                GrantedAt = DateTime.UtcNow,
            }
        );
        db.ActionDefinitions.AddRange(
            Action("integration:write", 30),
            Action("channelbot:read", 10),
            Action("channelbot:connect", 40)
        );
        return Task.CompletedTask;
    }

    private static ActionDefinition Action(string key, int level) =>
        new()
        {
            ActionKey = key,
            Plane = AuthPlane.Management,
            DefaultLevel = level,
            FloorLevel = level,
            FloorTier = DangerTier.Low,
        };

    private static User User(Guid id, string username) =>
        new()
        {
            Id = id,
            TwitchUserId = id.ToString("N")[^10..],
            Username = username,
            UsernameNormalized = username,
            DisplayName = username,
        };
}
