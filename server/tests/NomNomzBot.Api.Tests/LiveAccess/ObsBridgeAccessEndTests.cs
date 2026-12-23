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
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Domain.Obs.Entities;
using NomNomzBot.Infrastructure.Platform.Security;

namespace NomNomzBot.Api.Tests.LiveAccess;

/// <summary>An open OBS bridge closes when its key stops being accepted; other channels' bridges stay.</summary>
public sealed class ObsBridgeAccessEndTests : IAsyncLifetime
{
    private const string OwnerKey = "owner-bridge-key";
    private const string SecondKey = "second-bridge-key";

    private LiveAccessHost _live = null!;

    public async Task InitializeAsync()
    {
        _live = await LiveAccessHost.StartAsync();
        await _live.Host.SeedAsync(db =>
        {
            db.ObsConnections.AddRange(
                Connection(LiveAccessHost.OwnerChannel, OwnerKey),
                Connection(LiveAccessHost.SecondChannel, SecondKey)
            );
            return Task.CompletedTask;
        });
    }

    public async Task DisposeAsync() => await _live.DisposeAsync();

    [Fact]
    public async Task Turning_the_bridge_off_closes_that_bridge_only()
    {
        await using HubTestClient owner = await BridgeAsync(OwnerKey);
        await using HubTestClient second = await BridgeAsync(SecondKey);

        await _live.Host.SeedAsync(async db =>
        {
            ObsConnection row = await OwnerRowAsync(db.ObsConnections);
            row.IsEnabled = false;
        });

        await owner.ShouldBeClosedByServerAsync();
        await ShouldStillReceiveAsync(second);
    }

    [Fact]
    public async Task A_renewed_key_closes_the_old_bridge_when_the_grace_time_ends()
    {
        await using HubTestClient owner = await BridgeAsync(OwnerKey);

        await RotateAsync();
        _live.Time.Advance(TimeSpan.FromSeconds(15));
        await ShouldStillReceiveAsync(owner);

        _live.Time.Advance(BridgeTokenSeal.RotationGrace);

        await owner.ShouldBeClosedByServerAsync();
    }

    [Fact]
    public async Task A_key_renewed_twice_closes_the_old_bridge_at_once()
    {
        await using HubTestClient owner = await BridgeAsync(OwnerKey);

        await RotateAsync();
        await RotateAsync();

        await owner.ShouldBeClosedByServerAsync();
    }

    private async Task RotateAsync()
    {
        await using AsyncServiceScope scope = _live.Host.Services.CreateAsyncScope();
        await scope
            .ServiceProvider.GetRequiredService<IObsConnectionService>()
            .RotateBridgeTokenAsync(LiveAccessHost.OwnerChannel, "https://bot.example");
    }

    private async Task<HubTestClient> BridgeAsync(string key)
    {
        HubTestClient client = await HubTestClient.ConnectAsync(_live.Host.Server, "/hubs/obs");
        await client.InvokeAsync("Authenticate", key);
        (await client.NextPushAsync()).Target.Should().Be("SetObsCredentials");
        return client;
    }

    private async Task ShouldStillReceiveAsync(HubTestClient client)
    {
        await _live
            .Host.Services.GetRequiredService<IHubContext<OBSRelayHub>>()
            .Clients.All.SendAsync("Sentinel");
        (await client.NextPushAsync()).Target.Should().Be("Sentinel");
    }

    private static Task<ObsConnection> OwnerRowAsync(IQueryable<ObsConnection> connections) =>
        connections
            .IgnoreQueryFilters()
            .SingleAsync(c => c.BroadcasterId == LiveAccessHost.OwnerChannel);

    private static ObsConnection Connection(Guid channelId, string key) =>
        new()
        {
            BroadcasterId = channelId,
            Mode = "bridge",
            IsEnabled = true,
            BridgeTokenHash = BridgeTokenSeal.Hash(key),
        };
}
