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

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Api.Tests.Authentication;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Content.Identity;
using NomNomzBot.Infrastructure.Obs.Bridge;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Api.Tests.LiveAccess;

/// <summary>The socket test host with two channels, one moderator of both, and a clock the test moves.</summary>
public sealed class LiveAccessHost : IAsyncDisposable
{
    public static readonly Guid Admin = Guid.Parse("0192c000-0000-7000-8000-000000000a01");
    public static readonly Guid AdminChannel = Guid.Parse("0192c000-0000-7000-8000-000000000a02");
    public static readonly Guid Owner = Guid.Parse("0192c000-0000-7000-8000-000000000b01");
    public static readonly Guid OwnerChannel = Guid.Parse("0192c000-0000-7000-8000-000000000b02");
    public static readonly Guid Second = Guid.Parse("0192c000-0000-7000-8000-000000000c01");
    public static readonly Guid SecondChannel = Guid.Parse("0192c000-0000-7000-8000-000000000c02");
    public static readonly Guid Moderator = Guid.Parse("0192c000-0000-7000-8000-000000000d01");

    private LiveAccessHost(ActAsTestHost host, FakeTimeProvider time)
    {
        Host = host;
        Time = time;
    }

    internal ActAsTestHost Host { get; }
    public FakeTimeProvider Time { get; }

    public static async Task<LiveAccessHost> StartAsync()
    {
        FakeTimeProvider time = new(DateTimeOffset.UtcNow);
        ActAsTestHost host = await ActAsTestHost.StartAsync(
            Admin,
            configureServices: services =>
            {
                services.AddSingleton<TimeProvider>(time);
                services.AddSingleton<ObsBridgeCommandBook>();
                services.AddSingleton<ObsBridgeEvents>();
                services.AddSingleton<IObsBridgeRegistry, ObsBridgeRegistry>();
                services.AddSingleton(Substitute.For<ITokenProtector>());
            }
        );
        await host.SeedAsync(SeedAsync);
        return new LiveAccessHost(host, time);
    }

    public async Task<string> TokenAsync(Guid userId, Guid? channelId = null) =>
        (await Host.LoginAsync(userId, channelId)).AccessToken;

    public Task<HubTestClient> DashboardAsync(string token) =>
        HubTestClient.ConnectAsync(Host.Server, "/hubs/dashboard", token);

    public ValueTask DisposeAsync() => Host.DisposeAsync();

    private static async Task SeedAsync(AppDbContext db)
    {
        await new ActionDefinitionSeeder(db).SeedAsync();
        db.Users.AddRange(
            User(Admin, "platform_admin", isAdmin: true),
            User(Owner, "first_owner", isAdmin: false),
            User(Second, "second_owner", isAdmin: false),
            User(Moderator, "moderator", isAdmin: false)
        );
        db.Channels.AddRange(
            Channel(AdminChannel, Admin, "platform_admin"),
            Channel(OwnerChannel, Owner, "first_owner"),
            Channel(SecondChannel, Second, "second_owner")
        );
        db.ChannelMemberships.AddRange(Membership(OwnerChannel), Membership(SecondChannel));
    }

    private static ChannelMembership Membership(Guid channelId) =>
        new()
        {
            BroadcasterId = channelId,
            UserId = Moderator,
            ManagementRole = ManagementRole.Moderator,
            LevelValue = ManagementRole.Moderator.ToLevel(),
            Source = MembershipSource.TwitchBadge,
            GrantedAt = DateTime.UtcNow,
        };

    private static User User(Guid id, string username, bool isAdmin) =>
        new()
        {
            Id = id,
            TwitchUserId = id.ToString("N")[^10..],
            Username = username,
            UsernameNormalized = username,
            DisplayName = username,
            IsPlatformPrincipal = isAdmin,
        };

    private static Channel Channel(Guid id, Guid owner, string name) =>
        new()
        {
            Id = id,
            OwnerUserId = owner,
            Name = name,
            NameNormalized = name,
            TwitchChannelId = id.ToString("N")[^10..],
            ExternalChannelId = id.ToString("N")[^12..],
            IsOnboarded = true,
        };
}
