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

using System.Runtime.CompilerServices;
using System.Threading.Channels;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.CustomEvents.Services;
using NomNomzBot.Domain.CustomEvents.Entities;
using NomNomzBot.Domain.CustomEvents.Events;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Infrastructure.CustomEvents;
using NomNomzBot.Infrastructure.CustomEvents.Sockets;
using NomNomzBot.Infrastructure.Platform.Deployment;
using NomNomzBot.Infrastructure.Tests.Egress;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.CustomEvents;

/// <summary>
/// Proves the custom-data socket ingress runner (custom-events.md D2) by its consequences against the REAL
/// ingest path: a reconcile opens one connection for an enabled socket source, applies the sealed secret as the
/// preset's query-param token, and each inbound text frame flows through <see cref="CustomDataIngestService"/> —
/// extracting the mapped <c>bpm</c> field, publishing exactly one <see cref="CustomDataReceivedEvent"/>, and
/// stamping <c>LastReceivedAt</c>. The reconcile connects ONLY enabled socket sources whose host is on the
/// channel's allowed-hosts list, and closes a feed whose host leaves it.
/// </summary>
public sealed class CustomDataSocketHostedServiceTests
{
    private const string PulsoidHost = "dev.pulsoid.net";
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-000000000f01");
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    // A Pulsoid-shaped heart-rate frame: the field-map lifts $.data.heart_rate → bpm.
    private const string HeartRateFrame = """
        { "measured_at": 1710000000000, "data": { "heart_rate": 128 } }
        """;

    private static async Task<(
        CustomDataSocketHostedService Service,
        AuthDbContext Db,
        RecordingEventBus Bus,
        QueueFrameSource Frames
    )> BuildAsync()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.HttpEgressAllowlists.Add(ApprovedHosts.Row(Channel, PulsoidHost));
        await db.SaveChangesAsync();

        RecordingEventBus bus = new();
        CustomDataIngestService ingest = new(db, bus, Substitute.For<ICacheService>());

        ServiceCollection services = new();
        services.AddSingleton<IRunOnceGuard>(new NoOpRunOnceGuard());
        services.AddSingleton<IApplicationDbContext>(db);
        services.AddSingleton<ITokenProtector>(new PrefixProtector());
        services.AddSingleton<ICustomDataIngestService>(ingest);
        ServiceProvider provider = services.BuildServiceProvider();

        QueueFrameSource frames = new();
        CustomDataSocketHostedService service = new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            frames,
            TimeProvider.System,
            NullLogger<CustomDataSocketHostedService>.Instance
        );
        return (service, db, bus, frames);
    }

    private static CustomDataSource Source(
        string name = "heartrate",
        string sourceKind = "socket",
        bool enabled = true,
        string endpointUrl = "wss://dev.pulsoid.net/api/v1/data/real_time?access_token=",
        string? secret = "tok",
        string fieldMap = "{\"bpm\":\"$.data.heart_rate\"}"
    ) =>
        new()
        {
            BroadcasterId = Channel,
            Name = name,
            DisplayName = name,
            SourceKind = sourceKind,
            EndpointUrl = endpointUrl,
            AuthSecretCipher = secret is null ? null : $"sealed:{secret}",
            FieldMapJson = fieldMap,
            IsEnabled = enabled,
        };

    [Fact]
    public async Task Reconcile_StartsASocketRunner_WhoseFrameExtractsBpm_PublishesTheEvent_AndStampsLastReceived()
    {
        (
            CustomDataSocketHostedService service,
            AuthDbContext db,
            RecordingEventBus bus,
            QueueFrameSource frames
        ) = await BuildAsync();
        await using CustomDataSocketHostedService stopAfterTest = service;
        db.CustomDataSources.Add(Source());
        await db.SaveChangesAsync();
        frames.Enqueue(HeartRateFrame);

        await service.ReconcileOnceAsync(CancellationToken.None);
        (await frames.IngestedAsync(Patience)).Should().BeTrue();

        // The runner handed the transport the endpoint with the UNSEALED token appended as the query param.
        frames.ConnectedEndpoints.Should().HaveCount(1);
        frames
            .ConnectedEndpoints[0]
            .Should()
            .Be(new Uri("wss://dev.pulsoid.net/api/v1/data/real_time?access_token=tok"));

        // Consequence 1: exactly one CustomDataReceivedEvent, carrying the mapped field.
        CustomDataReceivedEvent published = bus
            .Published.OfType<CustomDataReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        published.SourceName.Should().Be("heartrate");
        published.Fields.Should().ContainKey("bpm").WhoseValue.Should().Be("128");
        published.RawPayload.Should().Contain("heart_rate");

        // Consequence 2: the source's LastReceivedAt is stamped by the ingest.
        CustomDataSource persisted = await db.CustomDataSources.SingleAsync();
        persisted.LastReceivedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task Reconcile_ConnectsOnlyEnabledSocketSources_IgnoringDisabledAndPollSources()
    {
        (CustomDataSocketHostedService service, AuthDbContext db, _, QueueFrameSource frames) =
            await BuildAsync();
        await using CustomDataSocketHostedService stopAfterTest = service;
        db.CustomDataSources.Add(Source(name: "heartrate")); // enabled socket → connects
        db.CustomDataSources.Add(Source(name: "disabled", enabled: false)); // disabled socket → ignored
        db.CustomDataSources.Add(
            Source(
                name: "ticker",
                sourceKind: "poll",
                endpointUrl: "https://api.example.com/ticker"
            )
        ); // enabled poll → ignored (owned by the poll worker)
        await db.SaveChangesAsync();

        await service.ReconcileOnceAsync(CancellationToken.None);
        (await frames.ConnectedAsync(Patience)).Should().BeTrue("runner startup is async");

        frames.ConnectedEndpoints.Should().HaveCount(1);
        frames.ConnectedEndpoints[0].Host.Should().Be(PulsoidHost);
    }

    [Fact]
    public async Task Reconcile_ClosesAnOpenFeed_WhoseHostIsSwitchedOff_AndStoresNoFurtherFrame()
    {
        (
            CustomDataSocketHostedService service,
            AuthDbContext db,
            RecordingEventBus bus,
            QueueFrameSource frames
        ) = await BuildAsync();
        await using CustomDataSocketHostedService stopAfterTest = service;
        db.CustomDataSources.Add(Source());
        await db.SaveChangesAsync();
        frames.Enqueue(HeartRateFrame);
        await service.ReconcileOnceAsync(CancellationToken.None);
        (await frames.IngestedAsync(Patience)).Should().BeTrue();

        (await db.HttpEgressAllowlists.SingleAsync()).IsEnabled = false;
        await db.SaveChangesAsync();
        await service.ReconcileOnceAsync(CancellationToken.None);
        frames.Enqueue(HeartRateFrame);

        frames.OpenConnections.Should().Be(0);
        bus.Published.OfType<CustomDataReceivedEvent>().Should().ContainSingle();
        (await db.CustomDataSources.SingleAsync()).LastError.Should().Contain(PulsoidHost);
    }

    [Fact]
    public async Task Reconcile_ConnectsAFeedAgain_WhenItsHostIsSwitchedOnAgain()
    {
        (CustomDataSocketHostedService service, AuthDbContext db, _, QueueFrameSource frames) =
            await BuildAsync();
        await using CustomDataSocketHostedService stopAfterTest = service;
        HttpEgressAllowlist host = await db.HttpEgressAllowlists.SingleAsync();
        host.IsEnabled = false;
        db.CustomDataSources.Add(Source());
        await db.SaveChangesAsync();
        await service.ReconcileOnceAsync(CancellationToken.None);
        (await frames.ConnectedAsync(TimeSpan.FromMilliseconds(500))).Should().BeFalse();

        host.IsEnabled = true;
        await db.SaveChangesAsync();
        await service.ReconcileOnceAsync(CancellationToken.None);

        (await frames.ConnectedAsync(Patience)).Should().BeTrue();
        (await db.CustomDataSources.SingleAsync()).LastError.Should().BeNull();
    }

    [Fact]
    public async Task Reconcile_DoesNotConnectAFeed_WhoseHostWasRemoved()
    {
        (CustomDataSocketHostedService service, AuthDbContext db, _, QueueFrameSource frames) =
            await BuildAsync();
        await using CustomDataSocketHostedService stopAfterTest = service;
        (await db.HttpEgressAllowlists.SingleAsync()).DeletedAt = DateTime.UtcNow;
        db.CustomDataSources.Add(Source());
        await db.SaveChangesAsync();

        await service.ReconcileOnceAsync(CancellationToken.None);

        (await frames.ConnectedAsync(TimeSpan.FromMilliseconds(500))).Should().BeFalse();
        frames.ConnectedEndpoints.Should().BeEmpty();
    }

    [Fact]
    public async Task ARenamedFeed_KeepsStoringItsFrames_UnderTheNewName()
    {
        (
            CustomDataSocketHostedService service,
            AuthDbContext db,
            RecordingEventBus bus,
            QueueFrameSource frames
        ) = await BuildAsync();
        await using CustomDataSocketHostedService stopAfterTest = service;
        CustomDataSource source = Source();
        db.CustomDataSources.Add(source);
        await db.SaveChangesAsync();
        await service.ReconcileOnceAsync(CancellationToken.None);
        (await frames.ConnectedAsync(Patience)).Should().BeTrue();

        source.Name = "pulse";
        await db.SaveChangesAsync();
        frames.Enqueue(HeartRateFrame);
        (await frames.IngestedAsync(Patience)).Should().BeTrue();

        bus.Published.OfType<CustomDataReceivedEvent>()
            .Should()
            .ContainSingle()
            .Which.SourceName.Should()
            .Be("pulse");
        (await db.CustomDataSources.SingleAsync()).LastReceivedAt.Should().NotBeNull();
    }

    // ─── scaffolding ───────────────────────────────────────────────────────────

    /// <summary>
    /// A scripted transport: an open socket that yields each frame a test enqueues until the runner is canceled.
    /// The runner asks for the next frame only after it ingested the last one, so <see cref="IngestedAsync"/>
    /// gives tests a race-free point to assert the consequences.
    /// </summary>
    private sealed class QueueFrameSource : ICustomDataSocketFrameSource
    {
        private readonly Channel<string> _frames =
            System.Threading.Channels.Channel.CreateUnbounded<string>();
        private readonly SemaphoreSlim _connected = new(0);
        private readonly SemaphoreSlim _ingested = new(0);
        private int _openConnections;

        public List<Uri> ConnectedEndpoints { get; } = [];
        public int OpenConnections => Volatile.Read(ref _openConnections);

        public void Enqueue(string frame) => _frames.Writer.TryWrite(frame);

        public Task<bool> ConnectedAsync(TimeSpan within) => _connected.WaitAsync(within);

        public Task<bool> IngestedAsync(TimeSpan within) => _ingested.WaitAsync(within);

        public async IAsyncEnumerable<string> ConnectAndReceiveAsync(
            Uri endpoint,
            [EnumeratorCancellation] CancellationToken ct
        )
        {
            ConnectedEndpoints.Add(endpoint);
            Interlocked.Increment(ref _openConnections);
            _connected.Release();
            try
            {
                await foreach (string frame in _frames.Reader.ReadAllAsync(ct))
                {
                    yield return frame;
                    _ingested.Release();
                }
            }
            finally
            {
                Interlocked.Decrement(ref _openConnections);
            }
        }
    }

    /// <summary>Transparent AEAD stand-in (<c>sealed:&lt;plaintext&gt;</c>) — the crypto is proven elsewhere.</summary>
    private sealed class PrefixProtector : ITokenProtector
    {
        public Task<string> ProtectAsync(
            string plaintext,
            TokenProtectionContext context,
            CancellationToken cancellationToken = default
        ) => Task.FromResult($"sealed:{plaintext}");

        public Task<string?> TryUnprotectAsync(
            string? sealedEnvelope,
            TokenProtectionContext context,
            CancellationToken cancellationToken = default
        ) =>
            Task.FromResult(
                (sealedEnvelope is not null && sealedEnvelope.StartsWith("sealed:")) switch
                {
                    true => sealedEnvelope["sealed:".Length..],
                    false => null,
                }
            );
    }
}
