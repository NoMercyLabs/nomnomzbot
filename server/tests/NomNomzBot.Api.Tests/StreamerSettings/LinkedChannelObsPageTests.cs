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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Application.Vts.Dtos;
using NomNomzBot.Application.Vts.Services;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Vts;
using NSubstitute;

namespace NomNomzBot.Api.Tests.StreamerSettings;

/// <summary>
/// One OBS and one VTube Studio per streamer: whichever linked channel is selected, the pages save the
/// connection of the main channel.
/// </summary>
public sealed class LinkedChannelObsPageTests : IAsyncLifetime
{
    private StreamerSettingsHost _host = null!;

    public async Task InitializeAsync() =>
        _host = await StreamerSettingsHost.StartAsync(RegisterConnections);

    public async Task DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task A_connection_saved_from_a_linked_channel_lands_on_the_main_channel()
    {
        HttpResponseMessage obs = await SaveObsAsync(
            StreamerSettingsHost.Owner,
            StreamerSettingsHost.Kick
        );
        HttpResponseMessage vts = await SaveVtsAsync(
            StreamerSettingsHost.Owner,
            StreamerSettingsHost.YouTube
        );

        obs.StatusCode.Should().Be(HttpStatusCode.OK, await obs.Content.ReadAsStringAsync());
        vts.StatusCode.Should().Be(HttpStatusCode.OK, await vts.Content.ReadAsStringAsync());
        (await ObsChannelsAsync()).Should().Equal(StreamerSettingsHost.Main);
        (await VtsChannelsAsync()).Should().Equal(StreamerSettingsHost.Main);
    }

    [Fact]
    public async Task A_helper_of_the_linked_channel_alone_saves_no_connection()
    {
        HttpResponseMessage obs = await SaveObsAsync(
            StreamerSettingsHost.LinkedHelper,
            StreamerSettingsHost.Kick
        );
        HttpResponseMessage vts = await SaveVtsAsync(
            StreamerSettingsHost.LinkedHelper,
            StreamerSettingsHost.YouTube
        );

        obs.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        vts.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ObsChannelsAsync()).Should().BeEmpty();
        (await VtsChannelsAsync()).Should().BeEmpty();
    }

    private Task<HttpResponseMessage> SaveObsAsync(Guid caller, Guid channel) =>
        _host.SendAsync(
            caller,
            channel,
            HttpMethod.Put,
            "obs/connection",
            new UpsertObsConnectionRequest
            {
                Mode = "bridge",
                IsEnabled = true,
                Port = 4460,
            }
        );

    private Task<HttpResponseMessage> SaveVtsAsync(Guid caller, Guid channel) =>
        _host.SendAsync(
            caller,
            channel,
            HttpMethod.Put,
            "vts/connection",
            new UpsertVtsConnectionRequest { Mode = "bridge", IsEnabled = true }
        );

    private Task<List<Guid>> ObsChannelsAsync() =>
        _host.ReadAsync(db => db.ObsConnections.Select(row => row.BroadcasterId).ToListAsync());

    private Task<List<Guid>> VtsChannelsAsync() =>
        _host.ReadAsync(db => db.VtsConnections.Select(row => row.BroadcasterId).ToListAsync());

    // The connections are real; OBS, VTube Studio and the secret store are the outside world.
    private static void RegisterConnections(IServiceCollection services)
    {
        services.AddScoped<IObsConnectionService, ObsConnectionService>();
        services.AddScoped<IVtsConnectionService, VtsConnectionService>();
        services.AddSingleton(Substitute.For<IObsControlService>());
        services.AddSingleton(Substitute.For<IObsBridgeRegistry>());
        services.AddSingleton(Substitute.For<ITokenProtector>());
        services.AddSingleton(Substitute.For<IVtsPluginAuthorizer>());
        services.AddSingleton(Substitute.For<IVtsControlService>());
    }
}
