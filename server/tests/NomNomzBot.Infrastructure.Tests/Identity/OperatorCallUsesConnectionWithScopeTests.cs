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
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Platform.Transport.Helix;
using NomNomzBot.Infrastructure.Platform.Transport.Helix.SubClients;
using NomNomzBot.Infrastructure.Tests.Federation;
using NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix;
using NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix.SubClients.Fakes;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// A moderator can hold two Twitch connections: the one of their own channel and their personal one. A call made
/// as them rides the connection that holds the scope of that call, never another person's.
/// </summary>
public sealed class OperatorCallUsesConnectionWithScopeTests
{
    private const string ModeratorTwitchId = "tw-mod";
    private const string BanScope = "moderator:manage:banned_users";
    private static readonly DateTime Older = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Newer = new(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task A_ban_rides_the_connection_that_holds_the_ban_scope(
        bool channelIsOlder,
        bool channelHoldsScope
    )
    {
        Harness harness = new();
        User moderator = await harness.AddUserAsync(ModeratorTwitchId);
        await harness.ConnectAsync(
            moderator,
            Guid.CreateVersion7(),
            "channel-token",
            ScopesWith(channelHoldsScope),
            CreatedWhen(channelIsOlder)
        );
        await harness.ConnectAsync(
            moderator,
            null,
            "personal-token",
            ScopesWith(!channelHoldsScope),
            CreatedWhen(!channelIsOlder)
        );

        Result<TwitchBanResult> result = await harness.BanAsync(moderator);

        result.IsSuccess.Should().BeTrue();
        harness
            .Wire.Requests.Should()
            .ContainSingle()
            .Which.AuthorizationParameter.Should()
            .Be(
                channelHoldsScope switch
                {
                    true => "channel-token",
                    false => "personal-token",
                }
            );
    }

    [Fact]
    public async Task A_disconnected_connection_that_once_held_the_scope_is_not_chosen()
    {
        Harness harness = new();
        User moderator = await harness.AddUserAsync(ModeratorTwitchId);
        IntegrationConnection disconnected = await harness.ConnectAsync(
            moderator,
            Guid.CreateVersion7(),
            "channel-token",
            ScopesWith(true),
            Older
        );
        await harness.Vault.RevokeConnectionAsync(disconnected.Id, "test");
        await harness.ConnectAsync(moderator, null, "personal-token", ScopesWith(true), Newer);

        Result<TwitchBanResult> result = await harness.BanAsync(moderator);

        result.IsSuccess.Should().BeTrue();
        harness
            .Wire.Requests.Should()
            .ContainSingle()
            .Which.AuthorizationParameter.Should()
            .Be("personal-token");
    }

    [Fact]
    public async Task Without_the_scope_the_answer_names_it_and_no_other_persons_token_is_used()
    {
        Harness harness = new();
        User moderator = await harness.AddUserAsync(ModeratorTwitchId);
        User streamer = await harness.AddUserAsync("tw-streamer");
        await harness.ConnectAsync(
            streamer,
            Guid.CreateVersion7(),
            "streamer-token",
            ScopesWith(true),
            Older
        );
        await harness.ConnectAsync(moderator, null, "personal-token", ScopesWith(false), Newer);

        Result<TwitchBanResult> result = await harness.BanAsync(moderator);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be(TwitchErrorCodes.MissingScope);
        result.ErrorMessage.Should().Be($"Missing required scope '{BanScope}'.");
        harness.Wire.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_scope_check_sees_the_connection_the_call_will_use(bool channelIsOlder)
    {
        Harness harness = new();
        User moderator = await harness.AddUserAsync(ModeratorTwitchId);
        await harness.ConnectAsync(
            moderator,
            Guid.CreateVersion7(),
            "channel-token",
            ScopesWith(false),
            CreatedWhen(channelIsOlder)
        );
        await harness.ConnectAsync(
            moderator,
            null,
            "personal-token",
            ScopesWith(true),
            CreatedWhen(!channelIsOlder)
        );

        (await harness.Resolver.HasUserScopeAsync(moderator.Id, BanScope)).Should().BeTrue();
        (await harness.Resolver.HasUserScopeAsync(moderator.Id, "moderator:manage:warnings"))
            .Should()
            .BeFalse();
    }

    [Fact]
    public async Task A_read_call_accepts_the_connection_that_may_manage_the_same_thing()
    {
        Harness harness = new();
        User moderator = await harness.AddUserAsync(ModeratorTwitchId);
        await harness.ConnectAsync(
            moderator,
            null,
            "personal-token",
            ["moderator:manage:shield_mode"],
            Older
        );

        Result<TwitchAccessContext> token = await harness.Resolver.GetUserTokenAsync(
            moderator.Id,
            "moderator:read:shield_mode"
        );

        token.Value.AccessToken.Should().Be("personal-token");
    }

    private static string[] ScopesWith(bool banScope) =>
        banScope switch
        {
            true => ["user:read:chat", BanScope],
            false => ["user:read:chat"],
        };

    private static DateTime CreatedWhen(bool older) =>
        older switch
        {
            true => Older,
            false => Newer,
        };

    private sealed class Harness
    {
        private const string BanAnswer = """
            {"data":[{"broadcaster_id":"tw-streamer","moderator_id":"tw-mod","user_id":"tw-target","created_at":"2026-06-01T00:00:00Z","end_time":null}]}
            """;

        private readonly AuthDbContext _db = AuthTestBuilder.NewContext();

        public Harness()
        {
            Vault = AuthTestBuilder.RealVault(_db);
            Resolver = new(
                _db,
                Vault,
                Substitute.For<ITwitchAuthService>(),
                Substitute.For<ITwitchAppTokenProvider>(),
                new RecordingEventBus(),
                Substitute.For<IDeploymentProfileService>()
            );
        }

        public IntegrationTokenVault Vault { get; }
        public TwitchTokenResolver Resolver { get; }
        public RecordingHelixHandler Wire { get; } =
            new([() => RecordingHelixHandler.Json(HttpStatusCode.OK, BanAnswer)]);

        public async Task<User> AddUserAsync(string twitchId)
        {
            User user = new()
            {
                TwitchUserId = twitchId,
                Platform = AuthEnums.Platform.Twitch,
                Username = twitchId,
                UsernameNormalized = twitchId,
                DisplayName = twitchId,
                Enabled = true,
            };
            _db.Users.Add(user);
            await _db.SaveChangesAsync();
            return user;
        }

        public async Task<IntegrationConnection> ConnectAsync(
            User user,
            Guid? channelId,
            string accessToken,
            string[] scopes,
            DateTime createdAt
        )
        {
            Result<IntegrationConnectionDto> connected = await Vault.UpsertConnectionAsync(
                new(
                    channelId,
                    AuthEnums.IntegrationProvider.Twitch,
                    user.TwitchUserId,
                    user.Username,
                    scopes,
                    "cid",
                    IsByok: false,
                    user.Id,
                    SettingsJson: null
                )
            );
            await Vault.StoreTokensAsync(
                connected.Value.Id,
                new(accessToken, "refresh", AppToken: null, DateTime.UtcNow.AddHours(4)),
                scopes
            );
            IntegrationConnection connection = await _db
                .IntegrationConnections.IgnoreQueryFilters()
                .SingleAsync(c => c.Id == connected.Value.Id);
            connection.CreatedAt = createdAt;
            await _db.SaveChangesAsync();
            return connection;
        }

        public Task<Result<TwitchBanResult>> BanAsync(User moderator)
        {
            TwitchAuthHeaderHandler auth = new(
                Options.Create(new TwitchOptions { ClientId = "cid" })
            )
            {
                InnerHandler = Wire,
            };
            OutboundSanctionAccessor sanctions = new();
            sanctions.Begin(OutboundSanction.UserAction("test", moderator.Id));
            TwitchHelixTransport transport = new(
                new SingleClientFactory(auth),
                Resolver,
                Substitute.For<ISystemCredentialsProvider>(),
                new RecordingEventBus(),
                sanctions,
                new TwitchReauthLedger(),
                NullLogger<TwitchHelixTransport>.Instance
            );
            TwitchModerationApi api = new(
                transport,
                new StubIdentityResolver(moderator.Id, ModeratorTwitchId),
                Resolver,
                new HttpContextAccessor(),
                new BotModerationMarks(TimeProvider.System)
            );
            return api.BanAsOperatorAsync(moderator.Id, "tw-streamer", "tw-target", "spam");
        }
    }
}
