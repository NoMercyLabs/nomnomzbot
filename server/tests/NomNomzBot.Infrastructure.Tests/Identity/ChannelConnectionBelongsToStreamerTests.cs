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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Infrastructure.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// The Twitch connection of a channel belongs to its streamer: only a sign-in with the channel's own Twitch
/// account writes it. Another person's sign-in keeps that person's token as their own.
/// </summary>
public sealed class ChannelConnectionBelongsToStreamerTests
{
    private const string StreamerTwitchId = "tw-100";
    private const string OtherTwitchId = "tw-200";
    private static readonly Guid StreamerId = Guid.Parse("0192a000-0000-7000-8000-00000000d001");
    private static readonly Guid ChannelId = Guid.Parse("0192a000-0000-7000-8000-00000000d002");
    private static readonly string[] StreamerScopes = ["user:read:chat", "channel:manage:raids"];

    [Theory]
    [InlineData(DeploymentMode.SelfHostLite)]
    [InlineData(DeploymentMode.SelfHostFull)]
    [InlineData(DeploymentMode.Saas)]
    public async Task Another_persons_sign_in_leaves_the_channel_connection_unchanged(
        DeploymentMode mode
    )
    {
        Harness harness = await Harness.WithStreamerAsync(mode);

        // Every scope the streamer granted and one more, so the narrower-token rule does not protect the row.
        await harness.SignInAsync(OtherTwitchId, "other", [.. StreamerScopes, "user:write:chat"]);

        IntegrationConnection connection = await harness.ChannelConnectionAsync();
        connection.ProviderAccountId.Should().Be(StreamerTwitchId);
        connection.ProviderAccountName.Should().Be("stoney");
        connection.ConnectedByUserId.Should().Be(StreamerId);
        connection.Status.Should().Be(AuthEnums.IntegrationStatus.Connected);
        connection.Scopes.Should().BeEquivalentTo(StreamerScopes);
        (await harness.TokensOfAsync(connection)).Should().Be(("old-access", "old-refresh"));
    }

    [Theory]
    [InlineData(DeploymentMode.SelfHostLite)]
    [InlineData(DeploymentMode.SelfHostFull)]
    [InlineData(DeploymentMode.Saas)]
    public async Task The_streamers_own_new_sign_in_renews_the_channel_connection(
        DeploymentMode mode
    )
    {
        Harness harness = await Harness.WithStreamerAsync(mode);

        await harness.SignInAsync(StreamerTwitchId, "new", StreamerScopes);

        IntegrationConnection connection = await harness.ChannelConnectionAsync();
        connection.ProviderAccountId.Should().Be(StreamerTwitchId);
        (await harness.TokensOfAsync(connection)).Should().Be(("new-access", "new-refresh"));
    }

    [Theory]
    [InlineData(DeploymentMode.SelfHostLite)]
    [InlineData(DeploymentMode.SelfHostFull)]
    [InlineData(DeploymentMode.Saas)]
    public async Task The_first_sign_in_makes_that_persons_channel_and_its_connection(
        DeploymentMode mode
    )
    {
        Harness harness = new(mode);

        await harness.SignInAsync(StreamerTwitchId, "first", StreamerScopes);

        Channel channel = await harness.Db.Channels.IgnoreQueryFilters().SingleAsync();
        channel.TwitchChannelId.Should().Be(StreamerTwitchId);
        channel.IsOnboarded.Should().BeTrue();
        IntegrationConnection connection = await harness
            .Db.IntegrationConnections.IgnoreQueryFilters()
            .SingleAsync();
        connection.BroadcasterId.Should().Be(channel.Id);
        (await harness.TokensOfAsync(connection)).Should().Be(("first-access", "first-refresh"));
    }

    [Fact]
    public async Task On_a_shared_channel_another_person_keeps_their_token_as_their_own()
    {
        Harness harness = await Harness.WithStreamerAsync(DeploymentMode.SelfHostLite);

        await harness.SignInAsync(OtherTwitchId, "other", ["user:read:chat"]);

        IntegrationConnection own = await harness.OwnConnectionAsync(OtherTwitchId);
        (await harness.TokensOfAsync(own)).Should().Be(("other-access", "other-refresh"));
        (await harness.Db.Channels.IgnoreQueryFilters().CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task A_smaller_sign_in_does_not_replace_another_persons_own_wider_token()
    {
        Harness harness = await Harness.WithStreamerAsync(DeploymentMode.SelfHostLite);
        await harness.ConnectAsync(
            null,
            OtherTwitchId,
            "wide",
            ["user:read:chat", "moderator:manage:banned_users"]
        );

        await harness.SignInAsync(OtherTwitchId, "small", ["user:read:chat"]);

        IntegrationConnection own = await harness.OwnConnectionAsync(OtherTwitchId);
        own.Scopes.Should().Contain("moderator:manage:banned_users");
        (await harness.TokensOfAsync(own)).Should().Be(("wide-access", "wide-refresh"));
    }

    [Fact]
    public async Task The_streamers_sign_in_takes_back_a_channel_connection_that_holds_another_account()
    {
        Harness harness = await Harness.WithStreamerAsync(DeploymentMode.SelfHostLite);
        await harness.ConnectAsync(
            ChannelId,
            OtherTwitchId,
            "other",
            [.. StreamerScopes, "user:write:chat"]
        );

        await harness.SignInAsync(StreamerTwitchId, "new", StreamerScopes);

        IntegrationConnection connection = await harness.ChannelConnectionAsync();
        connection.ProviderAccountId.Should().Be(StreamerTwitchId);
        (await harness.TokensOfAsync(connection)).Should().Be(("new-access", "new-refresh"));
    }

    [Fact]
    public async Task Another_persons_sign_in_does_not_announce_them_as_the_channels_owner()
    {
        Harness harness = await Harness.WithStreamerAsync(DeploymentMode.SelfHostLite);

        await harness.SignInAsync(OtherTwitchId, "other", ["user:read:chat"]);

        harness.Bus.Published.OfType<ChannelOnboardedEvent>().Should().BeEmpty();
    }

    private sealed class Harness(DeploymentMode mode)
    {
        private readonly AuthDbContext _db = AuthTestBuilder.NewContext();
        private IntegrationTokenVault? _vault;

        public AuthDbContext Db => _db;
        public RecordingEventBus Bus { get; } = new();
        private IntegrationTokenVault Vault => _vault ??= AuthTestBuilder.RealVault(_db);

        public static async Task<Harness> WithStreamerAsync(DeploymentMode mode)
        {
            Harness harness = new(mode);
            harness.Db.Users.Add(
                new()
                {
                    Id = StreamerId,
                    TwitchUserId = StreamerTwitchId,
                    Username = "stoney",
                    UsernameNormalized = "stoney",
                    DisplayName = "Stoney",
                }
            );
            harness.Db.Channels.Add(
                new()
                {
                    Id = ChannelId,
                    OwnerUserId = StreamerId,
                    TwitchChannelId = StreamerTwitchId,
                    Name = "stoney",
                    NameNormalized = "stoney",
                    IsOnboarded = true,
                }
            );
            await harness.Db.SaveChangesAsync();
            await harness.ConnectAsync(ChannelId, StreamerTwitchId, "old", StreamerScopes);
            return harness;
        }

        public async Task ConnectAsync(
            Guid? channelId,
            string twitchId,
            string tokenName,
            string[] scopes
        )
        {
            Result<IntegrationConnectionDto> connection = await Vault.UpsertConnectionAsync(
                new(
                    channelId,
                    AuthEnums.IntegrationProvider.Twitch,
                    twitchId,
                    twitchId switch
                    {
                        StreamerTwitchId => "stoney",
                        _ => twitchId,
                    },
                    scopes,
                    "public-client-id",
                    IsByok: false,
                    StreamerId,
                    SettingsJson: null
                )
            );
            Result stored = await Vault.StoreTokensAsync(
                connection.Value.Id,
                new(
                    $"{tokenName}-access",
                    $"{tokenName}-refresh",
                    AppToken: null,
                    DateTime.UtcNow.AddHours(4)
                ),
                scopes
            );
            stored.IsSuccess.Should().BeTrue();
        }

        public async Task SignInAsync(string twitchId, string tokenName, string[] scopes)
        {
            ITwitchAuthService twitch = Substitute.For<ITwitchAuthService>();
            twitch
                .ExchangeCodeAsync(
                    Arg.Any<string>(),
                    Arg.Any<string>(),
                    Arg.Any<CancellationToken>()
                )
                .Returns(
                    new TokenResult(
                        $"{tokenName}-access",
                        $"{tokenName}-refresh",
                        DateTime.UtcNow.AddHours(4),
                        scopes
                    )
                );
            AuthService service = AuthServiceReAuthOnboardingRepublishTests.Build(
                _db,
                Bus,
                Vault,
                twitchAuthOverride: twitch,
                mode: mode,
                signedInTwitchId: twitchId
            );

            Result<AuthResultDto> result = await service.HandleTwitchCallbackAsync(
                new() { Code = "auth-code" },
                new("web", "127.0.0.1", "test-agent")
            );
            result.IsSuccess.Should().BeTrue();
            _db.ChangeTracker.Clear();
        }

        public Task<IntegrationConnection> ChannelConnectionAsync() =>
            _db
                .IntegrationConnections.IgnoreQueryFilters()
                .SingleAsync(c => c.BroadcasterId == ChannelId);

        public Task<IntegrationConnection> OwnConnectionAsync(string twitchId) =>
            _db
                .IntegrationConnections.IgnoreQueryFilters()
                .SingleAsync(c => c.BroadcasterId == null && c.ProviderAccountId == twitchId);

        public async Task<(string Access, string Refresh)> TokensOfAsync(
            IntegrationConnection connection
        )
        {
            Result<DecryptedTokenDto> access = await Vault.GetAccessTokenAsync(connection.Id);
            Result<DecryptedTokenDto> refresh = await Vault.GetRefreshTokenAsync(connection.Id);
            return (access.Value.Value, refresh.Value.Value);
        }
    }
}
