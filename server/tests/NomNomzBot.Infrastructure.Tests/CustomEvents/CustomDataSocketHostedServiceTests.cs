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
using NomNomzBot.Domain.CustomEvents.Entities;
using NomNomzBot.Domain.CustomEvents.Events;
using NomNomzBot.Domain.Platform.Entities;

namespace NomNomzBot.Infrastructure.Tests.CustomEvents;

/// <summary>
/// Proves the custom-data socket ingress runner (custom-events.md D2) by its consequences against the REAL
/// ingest path: a reconcile opens one connection for an enabled socket source, applies the sealed secret as the
/// preset's query-param token, and each inbound text frame flows through the ingest service —
/// extracting the mapped <c>bpm</c> field, publishing exactly one <see cref="CustomDataReceivedEvent"/>, and
/// stamping <c>LastReceivedAt</c>. The reconcile connects ONLY enabled socket sources whose host is on the
/// channel's allowed-hosts list, and closes a feed whose host leaves it.
/// </summary>
public sealed class CustomDataSocketHostedServiceTests
{
    // A Pulsoid-shaped heart-rate frame: the field-map lifts $.data.heart_rate → bpm.
    private const string HeartRateFrame = """
        { "measured_at": 1710000000000, "data": { "heart_rate": 128 } }
        """;

    [Fact]
    public async Task Reconcile_StartsASocketRunner_WhoseFrameExtractsBpm_PublishesTheEvent_AndStampsLastReceived()
    {
        await using SocketFeedRig rig = await SocketFeedRig.BuildAsync();
        rig.Db.CustomDataSources.Add(SocketFeedRig.Source());
        await rig.Db.SaveChangesAsync();
        rig.Sockets.Send(HeartRateFrame);

        await rig.Service.ReconcileOnceAsync(CancellationToken.None);
        (await rig.Sockets.HandledAsync()).Should().BeTrue();

        // The runner handed the transport the endpoint with the UNSEALED token appended as the query param.
        rig.Sockets.ConnectedEndpoints.Should().HaveCount(1);
        rig.Sockets.ConnectedEndpoints[0]
            .Should()
            .Be(new Uri("wss://dev.pulsoid.net/api/v1/data/real_time?access_token=tok"));

        // Consequence 1: exactly one CustomDataReceivedEvent, carrying the mapped field.
        CustomDataReceivedEvent published = rig
            .Bus.Published.OfType<CustomDataReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        published.SourceName.Should().Be("heartrate");
        published.Fields.Should().ContainKey("bpm").WhoseValue.Should().Be("128");
        published.RawPayload.Should().Contain("heart_rate");

        // Consequence 2: the source's LastReceivedAt is stamped by the ingest.
        CustomDataSource persisted = await rig.Db.CustomDataSources.SingleAsync();
        persisted.LastReceivedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task Reconcile_ConnectsOnlyEnabledSocketSources_IgnoringDisabledAndPollSources()
    {
        await using SocketFeedRig rig = await SocketFeedRig.BuildAsync();
        rig.Db.CustomDataSources.Add(SocketFeedRig.Source(name: "heartrate")); // enabled socket → connects
        rig.Db.CustomDataSources.Add(SocketFeedRig.Source(name: "disabled", enabled: false)); // ignored
        rig.Db.CustomDataSources.Add(
            SocketFeedRig.Source(
                name: "ticker",
                sourceKind: "poll",
                endpointUrl: "https://api.example.com/ticker"
            )
        ); // enabled poll → ignored (owned by the poll worker)
        await rig.Db.SaveChangesAsync();

        await rig.Service.ReconcileOnceAsync(CancellationToken.None);
        (await rig.Sockets.ConnectedAsync()).Should().BeTrue("runner startup is async");

        rig.Sockets.ConnectedEndpoints.Should().HaveCount(1);
        rig.Sockets.ConnectedEndpoints[0].Host.Should().Be(SocketFeedRig.PulsoidHost);
    }

    [Fact]
    public async Task Reconcile_ClosesAnOpenFeed_WhoseHostIsSwitchedOff_AndStoresNoFurtherFrame()
    {
        await using SocketFeedRig rig = await SocketFeedRig.BuildAsync();
        rig.Db.CustomDataSources.Add(SocketFeedRig.Source());
        await rig.Db.SaveChangesAsync();
        rig.Sockets.Send(HeartRateFrame);
        await rig.Service.ReconcileOnceAsync(CancellationToken.None);
        (await rig.Sockets.HandledAsync()).Should().BeTrue();

        (await rig.Db.HttpEgressAllowlists.SingleAsync()).IsEnabled = false;
        await rig.Db.SaveChangesAsync();
        await rig.Service.ReconcileOnceAsync(CancellationToken.None);
        rig.Sockets.Send(HeartRateFrame);

        rig.Sockets.OpenConnections.Should().Be(0);
        rig.Bus.Published.OfType<CustomDataReceivedEvent>().Should().ContainSingle();
        (await rig.Db.CustomDataSources.SingleAsync())
            .LastError.Should()
            .Contain(SocketFeedRig.PulsoidHost);
    }

    [Fact]
    public async Task Reconcile_ConnectsAFeedAgain_WhenItsHostIsSwitchedOnAgain()
    {
        await using SocketFeedRig rig = await SocketFeedRig.BuildAsync();
        HttpEgressAllowlist host = await rig.Db.HttpEgressAllowlists.SingleAsync();
        host.IsEnabled = false;
        rig.Db.CustomDataSources.Add(SocketFeedRig.Source());
        await rig.Db.SaveChangesAsync();
        await rig.Service.ReconcileOnceAsync(CancellationToken.None);
        (await rig.Sockets.ConnectedAsync(TimeSpan.FromMilliseconds(500))).Should().BeFalse();

        host.IsEnabled = true;
        await rig.Db.SaveChangesAsync();
        await rig.Service.ReconcileOnceAsync(CancellationToken.None);

        (await rig.Sockets.ConnectedAsync()).Should().BeTrue();
        (await rig.Db.CustomDataSources.SingleAsync()).LastError.Should().BeNull();
    }

    [Fact]
    public async Task Reconcile_DoesNotConnectAFeed_WhoseHostWasRemoved()
    {
        await using SocketFeedRig rig = await SocketFeedRig.BuildAsync();
        (await rig.Db.HttpEgressAllowlists.SingleAsync()).DeletedAt = DateTime.UtcNow;
        rig.Db.CustomDataSources.Add(SocketFeedRig.Source());
        await rig.Db.SaveChangesAsync();

        await rig.Service.ReconcileOnceAsync(CancellationToken.None);

        (await rig.Sockets.ConnectedAsync(TimeSpan.FromMilliseconds(500))).Should().BeFalse();
        rig.Sockets.ConnectedEndpoints.Should().BeEmpty();
    }

    [Fact]
    public async Task ARenamedFeed_KeepsStoringItsFrames_UnderTheNewName()
    {
        await using SocketFeedRig rig = await SocketFeedRig.BuildAsync();
        CustomDataSource source = SocketFeedRig.Source();
        rig.Db.CustomDataSources.Add(source);
        await rig.Db.SaveChangesAsync();
        await rig.Service.ReconcileOnceAsync(CancellationToken.None);
        (await rig.Sockets.ConnectedAsync()).Should().BeTrue();

        source.Name = "pulse";
        await rig.Db.SaveChangesAsync();
        rig.Sockets.Send(HeartRateFrame);
        (await rig.Sockets.HandledAsync()).Should().BeTrue();

        rig.Bus.Published.OfType<CustomDataReceivedEvent>()
            .Should()
            .ContainSingle()
            .Which.SourceName.Should()
            .Be("pulse");
        (await rig.Db.CustomDataSources.SingleAsync()).LastReceivedAt.Should().NotBeNull();
    }
}
