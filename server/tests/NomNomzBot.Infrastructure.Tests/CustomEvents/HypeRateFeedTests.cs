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
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.CustomEvents.Services;
using NomNomzBot.Domain.CustomEvents.Entities;
using NomNomzBot.Domain.CustomEvents.Events;
using NomNomzBot.Infrastructure.CustomEvents;
using NomNomzBot.Infrastructure.CustomEvents.Presets;
using NomNomzBot.Infrastructure.Tests.Egress;

namespace NomNomzBot.Infrastructure.Tests.CustomEvents;

/// <summary>
/// A feed saved from the HypeRate preset, against a local server that behaves like HypeRate's: the heart rate
/// comes only after the join, the connection is kept open with a heartbeat, and a new connection joins again.
/// </summary>
public sealed class HypeRateFeedTests
{
    private const string DeviceId = "abc123";
    private const string ApiKey = "key-1";

    [Fact]
    public async Task TheFeed_JoinsTheDeviceChannel_AndReadsTheHeartRate()
    {
        using FakeHypeRateServer server = new(DeviceId);
        await using SocketFeedRig rig = await BuildAsync(server, HeartFeed(DeviceId));

        await rig.Service.ReconcileOnceAsync(CancellationToken.None);
        JObject join = await server.ReceivedAsync();
        (await server.HandledAsync()).Should().BeTrue();
        (await server.HandledAsync()).Should().BeTrue();

        join.Value<string>("event").Should().Be("phx_join");
        join.Value<string>("topic").Should().Be("hr:abc123");
        Uri address = server.ConnectedEndpoints.Should().ContainSingle().Subject;
        address.Host.Should().Be("app.hyperate.io");
        address.AbsolutePath.Should().Be("/socket/websocket");
        address.Query.Should().EndWith("token=key-1");

        // The join reply is no data: only the heart rate becomes an event.
        rig.Bus.Published.OfType<CustomDataReceivedEvent>()
            .Should()
            .ContainSingle()
            .Which.Fields.Should()
            .ContainKey("bpm")
            .WhoseValue.Should()
            .Be("72");
    }

    [Fact]
    public async Task TheFeed_SendsAHeartbeat_EveryTenSeconds()
    {
        using FakeHypeRateServer server = new(DeviceId);
        await using SocketFeedRig rig = await BuildAsync(server, HeartFeed(DeviceId));

        await rig.Service.ReconcileOnceAsync(CancellationToken.None);
        await server.ReceivedAsync();
        await rig.Clock.ElapseAsync(TimeSpan.FromSeconds(10));
        JObject first = await server.ReceivedAsync();
        await rig.Clock.ElapseAsync(TimeSpan.FromSeconds(10));
        JObject second = await server.ReceivedAsync();

        foreach (JObject heartbeat in new[] { first, second })
        {
            heartbeat.Value<string>("topic").Should().Be("phoenix");
            heartbeat.Value<string>("event").Should().Be("heartbeat");
        }
    }

    [Fact]
    public async Task AfterTheLineDrops_TheFeed_JoinsAgain()
    {
        using FakeHypeRateServer server = new(DeviceId);
        await using SocketFeedRig rig = await BuildAsync(server, HeartFeed(DeviceId));

        await rig.Service.ReconcileOnceAsync(CancellationToken.None);
        await server.ReceivedAsync();
        (await server.HandledAsync()).Should().BeTrue();
        (await server.HandledAsync()).Should().BeTrue();
        server.DropLine();
        await rig.Clock.ElapseAsync(TimeSpan.FromSeconds(5));
        JObject again = await server.ReceivedAsync();

        again.Value<string>("event").Should().Be("phx_join");
        again.Value<string>("topic").Should().Be("hr:abc123");
        server.ConnectedEndpoints.Should().HaveCount(2);
    }

    [Fact]
    public async Task WithoutADeviceCode_TheFeed_DoesNotConnect_AndSaysWhy()
    {
        using FakeHypeRateServer server = new(DeviceId);
        await using SocketFeedRig rig = await BuildAsync(server, HeartFeed(deviceId: ""));

        await rig.Service.ReconcileOnceAsync(CancellationToken.None);

        server.ConnectedEndpoints.Should().BeEmpty();
        (await rig.Db.CustomDataSources.SingleAsync())
            .LastError.Should()
            .Be(CustomDataFeedFailure.NoAddress);
    }

    [Fact]
    public async Task ARefusedConnection_LogsNeitherTheKey_NorTheDeviceCode()
    {
        await using SocketFeedRig rig = await SocketFeedRig.BuildAsync();
        await SaveAsync(rig, HeartFeed(DeviceId));
        rig.Sockets.Refuse(1);

        await rig.Service.ReconcileOnceAsync(CancellationToken.None);
        await rig.Clock.PendingAsync(TimeSpan.FromSeconds(5));

        List<string> messages = rig.Log.Entries.Select(entry => entry.Message).ToList();
        messages.Should().Contain(message => message.Contains("dropped"));
        messages.Should().NotContain(message => message.Contains(ApiKey));
        messages.Should().NotContain(message => message.Contains(DeviceId));
    }

    private static async Task<SocketFeedRig> BuildAsync(
        FakeHypeRateServer server,
        CustomDataSource feed
    )
    {
        SocketFeedRig rig = await SocketFeedRig.BuildAsync(server);
        await SaveAsync(rig, feed);
        return rig;
    }

    private static async Task SaveAsync(SocketFeedRig rig, CustomDataSource feed)
    {
        rig.Db.HttpEgressAllowlists.Add(
            ApprovedHosts.Row(SocketFeedRig.Channel, "app.hyperate.io")
        );
        rig.Db.CustomDataSources.Add(feed);
        await rig.Db.SaveChangesAsync();
    }

    /// <summary>The preset as a streamer saves it: the device code typed into the address, the key as secret.</summary>
    private static CustomDataSource HeartFeed(string deviceId)
    {
        HypeRatePreset preset = new();
        CustomDataSourceTemplate template = preset.Template;
        string address = template.DefaultEndpointUrl ?? string.Empty;
        CustomDataSource feed = SocketFeedRig.Source(
            endpointUrl: address.Replace("device=", $"device={deviceId}"),
            secret: ApiKey,
            fieldMap: JsonConvert.SerializeObject(template.DefaultFieldMap)
        );
        feed.PresetKey = preset.Key;
        return feed;
    }
}
