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
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Supporters.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Supporters.Entities;
using NomNomzBot.Infrastructure.Platform.Deployment;
using NomNomzBot.Infrastructure.Supporters;
using NomNomzBot.Infrastructure.Supporters.Adapters;
using NomNomzBot.Infrastructure.Supporters.Sockets;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Supporters;

/// <summary>
/// Proves the live-socket ingress runner (supporter-events.md §0 D3) by its consequences against the REAL
/// ingest path: a reconcile starts one runner for an enabled ws connection with a sealed key, its frames
/// translate through the provider profile and persist as <c>tip</c> <see cref="SupporterEvent"/>s (a
/// replayed frame after a reconnect dedups); a disabled connection starts nothing; a missing key marks the
/// connection <c>error</c> without a stream; disabling later stops the runner; and a denied run-once lease
/// keeps this instance socket-free.
/// </summary>
public sealed class SupporterSocketHostedServiceTests : IDisposable
{
    // Keeps the shared in-memory database alive for the test; each scope opens its OWN context over it.
    private SqliteConnection? _keepAlive;

    public void Dispose() => _keepAlive?.Dispose();

    private static readonly Guid Tenant = Guid.Parse("019f2900-4444-7000-8000-000000000001");

    private const string TipFrame = """
        { "type": "campaigntip.notify", "payload": { "campaignTip": { "id": "t-1", "displayName": "Someone", "grossAmountInCents": 500, "message": "hi" } } }
        """;

    private async Task<(
        SupporterSocketHostedService Service,
        Func<SupporterTestDbContext> OpenDb,
        QueueFrameSource Frames
    )> BuildAsync(
        bool enabled = true,
        string? secret = "pally-key",
        IRunOnceGuard? guard = null,
        Guid? oauthConnectionId = null,
        IIntegrationTokenVault? vault = null
    )
    {
        string connectionString =
            $"Data Source=file:{Guid.NewGuid():N}?mode=memory&cache=shared;Pooling=False";
        _keepAlive = new(connectionString);
        _keepAlive.Open();
        await using SupporterTestDbContext db = SupporterTestDbContext.Open(connectionString);
        await db.Database.EnsureCreatedAsync();
        db.Channels.Add(
            new()
            {
                Id = Tenant,
                TwitchChannelId = "1001",
                OwnerUserId = Guid.NewGuid(),
                Name = "c",
                NameNormalized = "c",
            }
        );
        db.SupporterConnections.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Tenant,
                SourceKey = "pally",
                ConnectionMode = "ws",
                IsEnabled = enabled,
                Status = "idle",
                AuthSecretCipher = secret is null ? null : $"sealed:{secret}",
                IntegrationConnectionId = oauthConnectionId,
            }
        );
        await db.SaveChangesAsync();

        ServiceCollection services = new();
        services.AddSingleton(guard ?? new NoOpRunOnceGuard());
        // The production lifetimes: one scoped context per scope (each over its own connection to the
        // shared database), and the real ingest service resolved per scope through DI.
        services.AddScoped<IApplicationDbContext>(_ =>
            SupporterTestDbContext.Open(connectionString)
        );
        services.AddSingleton<ITokenProtector>(new PrefixProtector());
        services.AddSingleton<ISupporterSource, PallySupporterSource>();
        services.AddSingleton(Substitute.For<IEventBus>());
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddScoped<ISupporterIngestService, SupporterIngestService>();
        services.AddSingleton(Substitute.For<IUserIdentityService>());
        services.AddSingleton(vault ?? Substitute.For<IIntegrationTokenVault>());
        ServiceProvider provider = services.BuildServiceProvider();

        QueueFrameSource frames = new();
        SupporterSocketHostedService service = new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            frames,
            [new PallySocketProfile()],
            TimeProvider.System,
            NullLogger<SupporterSocketHostedService>.Instance
        );
        return (service, () => SupporterTestDbContext.Open(connectionString), frames);
    }

    [Fact]
    public async Task Reconcile_StartsARunner_WhoseFramesPersistAsTips_AndAReplayDedups()
    {
        (
            SupporterSocketHostedService service,
            Func<SupporterTestDbContext> openDb,
            QueueFrameSource frames
        ) = await BuildAsync();
        frames.Enqueue(TipFrame);
        frames.Enqueue("pong"); // keepalive echo — never an event
        frames.Enqueue(TipFrame); // the same tip replayed (e.g. after a reconnect) — dedups

        await service.ReconcileOnceAsync(CancellationToken.None);
        // Every queued frame consumed (and its ingest awaited) by the runner.
        await frames.Drained.WaitAsync(TimeSpan.FromSeconds(10));

        frames.ConnectedSecrets.Should().HaveCount(1);
        frames
            .ConnectedSecrets[0]
            .Should()
            .Be("pally-key", "the runner hands the transport the UNSEALED key");

        await using SupporterTestDbContext db = openDb();
        List<SupporterEvent> events = await db.SupporterEvents.ToListAsync();
        events.Should().HaveCount(1, "the replayed frame dedups on the tip id");
        events[0].Kind.Should().Be("tip");
        events[0].SourceKey.Should().Be("pally");
        events[0].AmountMinor.Should().Be(500);
        events[0].ProviderTransactionId.Should().Be("t-1");

        await service.DisposeAsync();
    }

    [Fact]
    public async Task Reconcile_DisabledConnection_StartsNothing()
    {
        (SupporterSocketHostedService service, _, QueueFrameSource frames) = await BuildAsync(
            enabled: false
        );

        await service.ReconcileOnceAsync(CancellationToken.None);

        frames.ConnectedSecrets.Should().BeEmpty();
        await service.DisposeAsync();
    }

    [Fact]
    public async Task Reconcile_MissingKey_MarksTheConnectionError_WithoutAStream()
    {
        (
            SupporterSocketHostedService service,
            Func<SupporterTestDbContext> openDb,
            QueueFrameSource frames
        ) = await BuildAsync(secret: null);

        await service.ReconcileOnceAsync(CancellationToken.None);

        frames.ConnectedSecrets.Should().BeEmpty();
        await using SupporterTestDbContext db = openDb();
        (await db.SupporterConnections.SingleAsync()).Status.Should().Be("error");
        await service.DisposeAsync();
    }

    [Fact]
    public async Task Reconcile_DisablingLater_StopsTheRunner()
    {
        (
            SupporterSocketHostedService service,
            Func<SupporterTestDbContext> openDb,
            QueueFrameSource frames
        ) = await BuildAsync();

        await service.ReconcileOnceAsync(CancellationToken.None);
        await frames.FirstConnected.WaitAsync(TimeSpan.FromSeconds(10)); // runner startup is async
        frames.ConnectedSecrets.Should().HaveCount(1);

        await using SupporterTestDbContext db = openDb();
        SupporterConnection connection = await db.SupporterConnections.SingleAsync();
        connection.IsEnabled = false;
        await db.SaveChangesAsync();

        await service.ReconcileOnceAsync(CancellationToken.None);

        // The runner's stream was cancelled — the frame source observed the disconnect.
        frames.ActiveStreams.Should().Be(0);
        await service.DisposeAsync();
    }

    [Fact]
    public async Task Reconcile_OAuthLinkedConnection_ResolvesTheVaultTokenAsTheCredential()
    {
        // A TreatStream-style connection: no sealed secret — the credential is the vaulted OAuth token.
        Guid oauthId = Guid.Parse("019f2900-4444-7000-8000-0000000000bb");
        IIntegrationTokenVault vault = Substitute.For<IIntegrationTokenVault>();
        vault
            .GetAccessTokenAsync(oauthId, Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(new DecryptedTokenDto("vaulted-access", "Bearer", null, false))
            );
        (SupporterSocketHostedService service, _, QueueFrameSource frames) = await BuildAsync(
            secret: null,
            oauthConnectionId: oauthId,
            vault: vault
        );

        await service.ReconcileOnceAsync(CancellationToken.None);
        await frames.FirstConnected.WaitAsync(TimeSpan.FromSeconds(10));

        frames
            .ConnectedSecrets[0]
            .Should()
            .Be("vaulted-access", "the runner hands the transport the CURRENT vault token");
        await service.DisposeAsync();
    }

    [Fact]
    public async Task StopAsync_ReleasesTheRunOnceLease_BeforeDisposeAsync_SoASecondInstanceAcquiresImmediately()
    {
        // Z4 (zero-downtime deploys): the "supporters-socket" lease must free up during StopAsync's
        // shutdown sequence, not only when the DI container disposes this singleton at the very end of
        // host teardown (past the drain window) — otherwise an overlapping new instance during a deploy
        // would sit locked out of a resource the old instance has already stopped using.
        NoOpRunOnceGuard guard = new();
        (SupporterSocketHostedService service, _, QueueFrameSource frames) = await BuildAsync(
            guard: guard
        );

        await service.StartAsync(CancellationToken.None);
        await frames.FirstConnected.WaitAsync(TimeSpan.FromSeconds(10));

        await service.StopAsync(CancellationToken.None);

        // A second guard call for the SAME resource name — modeling a second, already-started instance
        // during a zero-downtime deploy — must succeed immediately after StopAsync returns, without
        // waiting for this service's DisposeAsync (which the DI container runs only after full teardown).
        await using IAsyncDisposable? secondLease = await guard.TryAcquireAsync(
            "supporters-socket",
            TimeSpan.FromMinutes(5),
            CancellationToken.None
        );
        secondLease
            .Should()
            .NotBeNull(
                "StopAsync must release the held lease so a second instance can acquire the same "
                    + "resource within seconds, not only after this instance is fully disposed"
            );

        await service.DisposeAsync();
    }

    [Fact]
    public async Task Reconcile_DeniedLease_KeepsThisInstanceSocketFree()
    {
        IRunOnceGuard denied = Substitute.For<IRunOnceGuard>();
        denied
            .TryAcquireAsync(Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns((IAsyncDisposable?)null);
        (SupporterSocketHostedService service, _, QueueFrameSource frames) = await BuildAsync(
            guard: denied
        );

        await service.ReconcileOnceAsync(CancellationToken.None);

        frames.ConnectedSecrets.Should().BeEmpty();
        await service.DisposeAsync();
    }

    // ─── scaffolding ───────────────────────────────────────────────────────────

    /// <summary>
    /// A scripted transport: yields the queued frames, then waits (an idle open socket) until cancelled.
    /// <see cref="Drained"/> completes when every queued frame has been consumed, giving tests a race-free
    /// point to assert the ingested consequences.
    /// </summary>
    private sealed class QueueFrameSource : ISocketFrameSource
    {
        private readonly Queue<string> _frames = new();
        private readonly TaskCompletionSource _drained = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        private readonly TaskCompletionSource _firstConnected = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        private int _active;

        public List<string> ConnectedSecrets { get; } = [];
        public int ActiveStreams => Volatile.Read(ref _active);
        public Task Drained => _drained.Task;
        public Task FirstConnected => _firstConnected.Task;

        public void Enqueue(string frame) => _frames.Enqueue(frame);

        public async IAsyncEnumerable<string> ConnectAndReceiveAsync(
            ISupporterSocketProfile profile,
            string secret,
            [EnumeratorCancellation] CancellationToken ct
        )
        {
            ConnectedSecrets.Add(secret);
            _firstConnected.TrySetResult();
            Interlocked.Increment(ref _active);
            try
            {
                while (_frames.Count > 0)
                {
                    string frame = _frames.Dequeue();
                    yield return frame;
                }
                _drained.TrySetResult();
                // An open, idle socket: stay connected until the runner is cancelled.
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            }
            finally
            {
                Interlocked.Decrement(ref _active);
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
