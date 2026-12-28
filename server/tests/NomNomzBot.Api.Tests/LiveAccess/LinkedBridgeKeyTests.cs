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

using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Obs.Entities;
using NomNomzBot.Domain.Obs.Events;
using NomNomzBot.Infrastructure.Platform.Security;
using NSubstitute;

namespace NomNomzBot.Api.Tests.LiveAccess;

/// <summary>A key made earlier on the Kick channel still connects, and its bridge serves the one OBS of the streamer.</summary>
public sealed class LinkedBridgeKeyTests : IAsyncLifetime
{
    private const string MainKey = "main-bridge-key";
    private const string KickKey = "kick-bridge-key";
    private const int MainPort = 4460;
    private static readonly Guid Kick = Guid.Parse("0192c000-0000-7000-8000-000000000b03");

    private LiveAccessHost _live = null!;

    public async Task InitializeAsync()
    {
        _live = await LiveAccessHost.StartAsync();
        await _live.Host.SeedAsync(db =>
        {
            db.Channels.Add(
                new()
                {
                    Id = Kick,
                    OwnerUserId = LiveAccessHost.Owner,
                    Name = "first_owner_kick",
                    NameNormalized = "first_owner_kick",
                    Provider = AuthEnums.Platform.Kick,
                    ExternalChannelId = "kick-b03",
                    IsOnboarded = true,
                }
            );
            db.ObsConnections.AddRange(
                Connection(LiveAccessHost.OwnerChannel, MainKey, MainPort),
                Connection(Kick, KickKey, 4455)
            );
            return Task.CompletedTask;
        });
    }

    public async Task DisposeAsync() => await _live.DisposeAsync();

    [Fact]
    public async Task Two_bridges_in_one_obs_tell_an_event_once_and_under_the_main_channel()
    {
        await using HubTestClient main = await BridgeAsync(MainKey);
        await using HubTestClient kick = await BridgeAsync(KickKey);

        await main.InvokeAsync("ForwardObsEvent", "SceneCreated", "{}");
        await kick.InvokeAsync("ForwardObsEvent", "SceneCreated", "{}");
        await main.InvokeAsync("ForwardObsEvent", "Last", "{}");
        await kick.InvokeAsync("ForwardObsEvent", "Last", "{}");

        (await PublishedUntilAsync("Last"))
            .Should()
            .Equal(
                (LiveAccessHost.OwnerChannel, "SceneCreated"),
                (LiveAccessHost.OwnerChannel, "Last")
            );
    }

    [Fact]
    public async Task A_linked_bridge_is_silent_while_the_main_channel_hears_obs_directly()
    {
        await using HubTestClient kick = await BridgeAsync(KickKey);

        await SetMainModeAsync("direct");
        await kick.InvokeAsync("ForwardObsEvent", "HeardTwice", "{}");
        await SetMainModeAsync("bridge");
        await kick.InvokeAsync("ForwardObsEvent", "Last", "{}");

        (await PublishedUntilAsync("Last")).Should().Equal((LiveAccessHost.OwnerChannel, "Last"));
    }

    [Fact]
    public async Task A_new_main_key_ends_the_linked_key_after_15_minutes()
    {
        await using HubTestClient kick = await BridgeAsync(KickKey);

        await WithConnectionsAsync(connections =>
            connections.RotateBridgeTokenAsync(LiveAccessHost.OwnerChannel, "https://bot.example")
        );
        _live.Time.Advance(TimeSpan.FromMinutes(14));
        await using HubTestClient inGrace = await BridgeAsync(KickKey);
        _live.Time.Advance(TimeSpan.FromMinutes(2));

        await kick.ShouldBeClosedByServerAsync();
        await inGrace.ShouldBeClosedByServerAsync();
    }

    [Fact]
    public async Task Ending_the_main_connection_ends_the_linked_key_and_never_the_other_way_round()
    {
        await using HubTestClient main = await BridgeAsync(MainKey);
        await using HubTestClient kick = await BridgeAsync(KickKey);

        await WithConnectionsAsync(connections => connections.DisconnectAsync(Kick));
        await kick.ShouldBeClosedByServerAsync();
        ObsConnection kept = await RowAsync(LiveAccessHost.OwnerChannel);
        kept.IsEnabled.Should().BeTrue();
        kept.BridgeTokenHash.Should().Be(BridgeTokenSeal.Hash(MainKey));

        await _live.Host.SeedAsync(async db =>
        {
            ObsConnection row = await db
                .ObsConnections.IgnoreQueryFilters()
                .SingleAsync(row => row.BroadcasterId == Kick);
            row.IsEnabled = true;
            row.BridgeTokenHash = BridgeTokenSeal.Hash(KickKey);
        });
        await WithConnectionsAsync(connections =>
            connections.DisconnectAsync(LiveAccessHost.OwnerChannel)
        );

        await main.ShouldBeClosedByServerAsync();
        (await RowAsync(Kick)).BridgeTokenHash.Should().BeNull();
    }

    private async Task<HubTestClient> BridgeAsync(string key)
    {
        HubTestClient client = await HubTestClient.ConnectAsync(_live.Host.Server, "/hubs/obs");
        await client.InvokeAsync("Authenticate", key);
        (string target, JsonArray arguments) = await client.NextPushAsync();
        target.Should().Be("SetObsCredentials");
        arguments[1]!.GetValue<int>().Should().Be(MainPort, "the main row knows where OBS listens");
        return client;
    }

    private async Task<List<(Guid Channel, string Kind)>> PublishedUntilAsync(string last)
    {
        List<(Guid Channel, string Kind)> published = [];
        for (int attempt = 0; attempt < 500; attempt++)
        {
            published =
            [
                .. _live
                    .Host.EventBus.ReceivedCalls()
                    .SelectMany(call => call.GetArguments())
                    .OfType<ObsEventReceivedEvent>()
                    .Select(received => (received.BroadcasterId, received.ObsEventType)),
            ];
            if (published.Any(received => received.Kind == last))
                break;
            await Task.Delay(20);
        }
        return published;
    }

    private async Task WithConnectionsAsync(Func<IObsConnectionService, Task> act)
    {
        await using AsyncServiceScope scope = _live.Host.Services.CreateAsyncScope();
        await act(scope.ServiceProvider.GetRequiredService<IObsConnectionService>());
    }

    private Task SetMainModeAsync(string mode) =>
        _live.Host.SeedAsync(async db =>
        {
            ObsConnection row = await db
                .ObsConnections.IgnoreQueryFilters()
                .SingleAsync(row => row.BroadcasterId == LiveAccessHost.OwnerChannel);
            row.Mode = mode;
        });

    private Task<ObsConnection> RowAsync(Guid channel) =>
        _live.Host.ReadAsync(db =>
            db.ObsConnections.IgnoreQueryFilters()
                .AsNoTracking()
                .SingleAsync(row => row.BroadcasterId == channel)
        );

    private static ObsConnection Connection(Guid channel, string key, int port) =>
        new()
        {
            BroadcasterId = channel,
            Mode = "bridge",
            IsEnabled = true,
            Port = port,
            BridgeTokenHash = BridgeTokenSeal.Hash(key),
        };
}
