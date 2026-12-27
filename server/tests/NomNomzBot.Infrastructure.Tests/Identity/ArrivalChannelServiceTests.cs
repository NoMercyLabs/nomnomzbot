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
using Microsoft.Extensions.Configuration;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.YouTube;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Integrations;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>A person with only Kick makes one channel, with the permissions they gave at the sign-in.</summary>
public sealed class ArrivalChannelServiceTests
{
    private const string Kick = AuthEnums.LoginProvider.Kick;
    private const string AccountId = "778";
    private const string App = "kick-client-id";

    private static readonly string[] StreamerScopes =
    [
        "user:read",
        "chat:write",
        "channel:read",
        "channel:write",
        "moderation:ban",
        "moderation:chat_message:manage",
        "events:subscribe",
    ];

    private readonly string _database = Guid.NewGuid().ToString();
    private readonly ConnectionRefreshGate _gate = new();

    [Fact]
    public async Task Without_the_streamer_permissions_there_is_no_channel()
    {
        await using AuthDbContext db = AuthTestBuilder.NewContext(_database);
        Guid person = await SignedInPersonAsync(db);

        Result<ArrivalDto> result = await ServiceOver(db).CreateAsync(person);

        result.ErrorCode.Should().Be("STREAMER_PERMISSIONS_NEEDED");
        (await db.Channels.IgnoreQueryFilters().CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Two_requests_at_once_make_one_channel_that_holds_the_token()
    {
        await using AuthDbContext db = AuthTestBuilder.NewContext(_database);
        Guid person = await SignedInPersonAsync(db);
        await GrantsOver(db).KeepAsync(person, StreamerSignIn());
        await using AuthDbContext first = AuthTestBuilder.NewContext(_database);
        await using AuthDbContext second = AuthTestBuilder.NewContext(_database);

        Result<ArrivalDto>[] results = await Task.WhenAll(
            ServiceOver(first).CreateAsync(person),
            ServiceOver(second).CreateAsync(person)
        );

        db.ChangeTracker.Clear();
        Channel channel = await db.Channels.IgnoreQueryFilters().SingleAsync();
        channel.OwnerUserId.Should().Be(person);
        channel.ExternalChannelId.Should().Be(AccountId);
        channel.BotChoice.Should().BeNull();
        results.Select(result => result.Value.OwnChannelId).Should().AllBeEquivalentTo(channel.Id);

        PlatformConnection platform = await db
            .PlatformConnections.IgnoreQueryFilters()
            .SingleAsync();
        platform.ChannelId.Should().Be(channel.Id);

        IntegrationConnection live = await LiveConnectionAsync(db);
        live.BroadcasterId.Should().Be(channel.Id);
        (await AuthTestBuilder.RealVault(db).GetAccessTokenAsync(live.Id))
            .Value.Value.Should()
            .Be("sign-in-access");
    }

    [Fact]
    public async Task A_channel_that_holds_more_permissions_keeps_its_own_token()
    {
        await using AuthDbContext db = AuthTestBuilder.NewContext(_database);
        Guid person = await SignedInPersonAsync(db);
        await GrantsOver(db).KeepAsync(person, StreamerSignIn());
        await ServiceOver(db).CreateAsync(person);
        Guid channelId = (await db.Channels.IgnoreQueryFilters().SingleAsync()).Id;
        IntegrationTokenVault vault = AuthTestBuilder.RealVault(db);
        string[] wider = [.. StreamerScopes, "channel:rewards:write"];
        Result<IntegrationConnectionDto> held = await vault.UpsertConnectionAsync(
            new(
                channelId,
                Kick,
                AccountId,
                "kickstreamer",
                wider,
                App,
                IsByok: false,
                person,
                SettingsJson: null
            )
        );
        await vault.StoreTokensAsync(
            held.Value.Id,
            new("wider-access", "wider-refresh", AppToken: null, AccessExpiresAt: null)
        );
        await GrantsOver(db).KeepAsync(person, StreamerSignIn());

        Result<ArrivalDto> result = await ServiceOver(db).CreateAsync(person);

        result.IsSuccess.Should().BeTrue();
        db.ChangeTracker.Clear();
        IntegrationConnection live = await LiveConnectionAsync(db);
        live.Id.Should().Be(held.Value.Id);
        live.Scopes.Should().BeEquivalentTo(wider);
        (await vault.GetAccessTokenAsync(live.Id)).Value.Value.Should().Be("wider-access");
    }

    private static Task<IntegrationConnection> LiveConnectionAsync(AuthDbContext db) =>
        db
            .IntegrationConnections.IgnoreQueryFilters()
            .SingleAsync(connection => connection.Status == AuthEnums.IntegrationStatus.Connected);

    private static async Task<Guid> SignedInPersonAsync(AuthDbContext db)
    {
        User person = new()
        {
            Platform = Kick,
            Username = "kickstreamer",
            UsernameNormalized = "kickstreamer",
            DisplayName = "KickStreamer",
            Enabled = true,
        };
        db.Users.Add(person);
        db.UserIdentities.Add(
            new()
            {
                UserId = person.Id,
                Provider = Kick,
                ProviderUserId = AccountId,
                ProviderUsername = "kickstreamer",
                ProviderDisplayName = "KickStreamer",
                IsPrimary = true,
                LastLoginAt = DateTime.UtcNow,
            }
        );
        await db.SaveChangesAsync();
        return person.Id;
    }

    private static ExternalIdentityProof StreamerSignIn() =>
        new(
            Kick,
            AccountId,
            "kickstreamer",
            DisplayName: "KickStreamer",
            AvatarUrl: null,
            ConnectionId: null,
            new StreamerGrant(
                new("sign-in-access", "sign-in-refresh", AppToken: null, AccessExpiresAt: null),
                StreamerScopes,
                App
            )
        );

    private static StreamerGrantService GrantsOver(AuthDbContext db) =>
        new(
            db,
            AuthTestBuilder.RealVault(db),
            new OAuthProviderRegistry(new ConfigurationBuilder().Build())
        );

    private ArrivalChannelService ServiceOver(AuthDbContext db) =>
        new(
            db,
            _gate,
            GrantsOver(db),
            AuthTestBuilder.RealVault(db),
            new PlatformChannelProvisioner(db, new(DeploymentMode.Saas), TimeProvider.System),
            Substitute.For<IYouTubeLiveChatClient>(),
            new ArrivalService(db, TimeProvider.System),
            new RecordingEventBus(),
            TimeProvider.System
        );
}
