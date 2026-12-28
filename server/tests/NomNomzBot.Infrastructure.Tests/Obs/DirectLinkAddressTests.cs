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
using System.Net.Sockets;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces.Crypto;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Application.Vts.Dtos;
using NomNomzBot.Application.Vts.Services;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Obs.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Vts.Entities;
using NomNomzBot.Domain.Vts.Events;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Obs.Bridge;
using NomNomzBot.Infrastructure.Obs.Transport;
using NomNomzBot.Infrastructure.Platform.Deployment;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Vts;
using NomNomzBot.Infrastructure.Vts;
using NomNomzBot.Infrastructure.Vts.Transport;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Obs;

/// <summary>
/// A direct OBS or VTube Studio link fits the place the bot runs. The hosted bot dials public addresses only
/// and points to the bridge; a self-hosted bot dials the home network as always. The dials here run through
/// the production socket factory, so the address checked is the address dialed.
/// </summary>
public sealed class DirectLinkAddressTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000f157");
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private const string ObsRefused = "OBS_ADDRESS_NOT_PUBLIC";
    private const string VtsRefused = "VTS_ADDRESS_NOT_PUBLIC";

    // TEST-NET-3 (RFC 5737): a public range nobody answers on, so a dial there stays pending.
    private const string PublicAddress = "203.0.113.10";

    public static TheoryData<string> InternalHosts =>
        ["127.0.0.1", "localhost", "[::1]", "10.0.0.5", "192.168.1.20", "169.254.169.254"];

    [Theory]
    [MemberData(nameof(InternalHosts))]
    public async Task Hosted_obs_link_is_refused_before_any_connection(string host)
    {
        using LoopbackPort port = new();
        await using ServiceProvider provider = Build(DeploymentMode.Saas);
        SeedObs(provider, host, port.Number);
        using CancellationTokenSource patience = new(Patience);

        Result<ObsResponse> sent = await provider
            .GetRequiredService<DirectObsTransport>()
            .SendAsync(Channel, Guid.CreateVersion7(), new("GetVersion", null), patience.Token);

        sent.ErrorCode.Should().Be(ObsRefused);
        sent.ErrorMessage.Should().Contain("bridge");
        port.WasDialed.Should().BeFalse();

        // The dashboard recognizes the stored reason by the words "public address".
        ObsConnection stored = await provider
            .GetRequiredService<ObsTestDbContext>()
            .ObsConnections.SingleAsync();
        stored.LastError.Should().Contain("public address").And.Contain("bridge");
        stored.Host.Should().Be(host);
        stored.IsEnabled.Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(InternalHosts))]
    public async Task Hosted_vts_link_is_refused_before_any_connection(string host)
    {
        using LoopbackPort port = new();
        await using ServiceProvider provider = Build(DeploymentMode.Saas);
        string endpoint = SeedVts(provider, host, port.Number);
        using CancellationTokenSource patience = new(Patience);

        Result<string> sent = await provider
            .GetRequiredService<DirectVtsTransport>()
            .RequestAsync(Channel, "StatisticsRequest", dataJson: null, patience.Token);

        sent.ErrorCode.Should().Be(VtsRefused);
        sent.ErrorMessage.Should().Contain("bridge");
        port.WasDialed.Should().BeFalse();

        VtsConnection stored = await StoredVtsAsync(provider);
        stored.Status.Should().Be("address_refused");
        stored.Endpoint.Should().Be(endpoint);
        stored.IsEnabled.Should().BeTrue();
        provider
            .GetRequiredService<RecordingEventBus>()
            .Published.OfType<VtsStatusChangedEvent>()
            .Single()
            .Status.Should()
            .Be("address_refused");
    }

    [Theory]
    [MemberData(nameof(InternalHosts))]
    public async Task Hosted_vts_approval_is_refused_before_any_connection(string host)
    {
        using LoopbackPort port = new();
        await using ServiceProvider provider = Build(DeploymentMode.Saas);
        SeedVts(provider, host, port.Number);
        using CancellationTokenSource patience = new(Patience);

        Result approved = await provider
            .GetRequiredService<IVtsPluginAuthorizer>()
            .AuthorizeAsync(Channel, patience.Token);

        approved.ErrorCode.Should().Be(VtsRefused);
        port.WasDialed.Should().BeFalse();
        (await StoredVtsAsync(provider)).Status.Should().Be("address_refused");
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("localhost")]
    public async Task Self_hosted_links_still_reach_the_home_network(string host)
    {
        using LoopbackPort port = new();
        await using ServiceProvider provider = Build(DeploymentMode.SelfHostFull);
        SeedObs(provider, host, port.Number);
        SeedVts(provider, host, port.Number);
        using CancellationTokenSource patience = new(Patience);

        Task<Result<ObsResponse>> obs = provider
            .GetRequiredService<DirectObsTransport>()
            .SendAsync(Channel, Guid.CreateVersion7(), new("GetVersion", null), patience.Token);
        await port.AnswerNotFoundAsync(patience.Token);
        (await obs).ErrorCode.Should().Be("OBS_NOT_CONNECTED");

        Task<Result<string>> vts = provider
            .GetRequiredService<DirectVtsTransport>()
            .RequestAsync(Channel, "StatisticsRequest", dataJson: null, patience.Token);
        await port.AnswerNotFoundAsync(patience.Token);
        (await vts).ErrorCode.Should().Be("VTS_NOT_CONNECTED");
    }

    [Theory]
    [InlineData(DeploymentMode.Saas)]
    [InlineData(DeploymentMode.SelfHostFull)]
    public async Task A_public_address_is_dialed_in_both_modes(DeploymentMode mode)
    {
        await using ServiceProvider provider = Build(mode);
        IObsSocketFactory factory = provider.GetRequiredService<IObsSocketFactory>();
        using CancellationTokenSource patience = new(TimeSpan.FromSeconds(1));

        Exception? failure = await Record.ExceptionAsync(() =>
            factory.ConnectAsync(new($"ws://{PublicAddress}:4455"), patience.Token)
        );

        // Nobody answers there, so the dial can only run out of time or be unreachable: never be refused.
        failure.Should().NotBeNull();
        failure.ToString().Should().NotContain("non-public");
    }

    [Theory]
    [MemberData(nameof(InternalHosts))]
    public async Task Hosted_save_of_an_internal_address_is_refused_and_changes_nothing(string host)
    {
        await using ServiceProvider provider = Build(DeploymentMode.Saas);

        Result<ObsConnectionDto> obs = await SaveObsAsync(provider, "direct", host, enabled: true);
        Result<VtsConnectionDto> vts = await SaveVtsAsync(provider, "direct", host, enabled: true);

        obs.ErrorCode.Should().Be(ObsRefused);
        obs.ErrorMessage.Should().Contain("bridge");
        vts.ErrorCode.Should().Be(VtsRefused);
        vts.ErrorMessage.Should().Contain("bridge");
        (await provider.GetRequiredService<ObsTestDbContext>().ObsConnections.CountAsync())
            .Should()
            .Be(0);
        (await provider.GetRequiredService<VtsTestDbContext>().VtsConnections.CountAsync())
            .Should()
            .Be(0);
    }

    [Theory]
    [InlineData(DeploymentMode.Saas, PublicAddress)]
    [InlineData(DeploymentMode.SelfHostFull, PublicAddress)]
    [InlineData(DeploymentMode.SelfHostFull, "192.168.1.20")]
    [InlineData(DeploymentMode.SelfHostLite, "127.0.0.1")]
    public async Task A_save_that_fits_the_place_the_bot_runs_is_stored(
        DeploymentMode mode,
        string host
    )
    {
        await using ServiceProvider provider = Build(mode);

        Result<ObsConnectionDto> obs = await SaveObsAsync(provider, "direct", host, enabled: true);
        Result<VtsConnectionDto> vts = await SaveVtsAsync(provider, "direct", host, enabled: true);

        obs.Value.Host.Should().Be(host);
        vts.Value.Endpoint.Should().Be($"ws://{host}:8001");
    }

    [Theory]
    [InlineData("bridge", true)]
    [InlineData("direct", false)]
    public async Task A_refused_link_can_move_to_the_bridge_or_be_switched_off(
        string mode,
        bool enabled
    )
    {
        await using ServiceProvider provider = Build(DeploymentMode.Saas);
        SeedObs(provider, "192.168.1.20", 4455);
        SeedVts(provider, "192.168.1.20", 8001);
        ObsConnection refusedObs = await provider
            .GetRequiredService<ObsTestDbContext>()
            .ObsConnections.SingleAsync();
        refusedObs.LastError = "OBS is not at a public address.";
        await provider.GetRequiredService<ObsTestDbContext>().SaveChangesAsync();
        (await StoredVtsAsync(provider)).Status = "address_refused";
        await provider.GetRequiredService<VtsTestDbContext>().SaveChangesAsync();

        ObsConnectionDto obs = (await SaveObsAsync(provider, mode, "192.168.1.20", enabled)).Value;
        VtsConnectionDto vts = (await SaveVtsAsync(provider, mode, "192.168.1.20", enabled)).Value;

        obs.Mode.Should().Be(mode);
        obs.IsEnabled.Should().Be(enabled);
        obs.LastError.Should().BeNull();
        vts.Mode.Should().Be(mode);
        vts.IsEnabled.Should().Be(enabled);
        vts.Status.Should().Be("authorized");
    }

    private static Task<Result<ObsConnectionDto>> SaveObsAsync(
        ServiceProvider provider,
        string mode,
        string host,
        bool enabled
    ) =>
        provider
            .GetRequiredService<IObsConnectionService>()
            .UpsertAsync(
                Channel,
                new()
                {
                    Mode = mode,
                    Host = host,
                    Port = 4455,
                    IsEnabled = enabled,
                }
            );

    private static Task<Result<VtsConnectionDto>> SaveVtsAsync(
        ServiceProvider provider,
        string mode,
        string host,
        bool enabled
    ) =>
        provider
            .GetRequiredService<IVtsConnectionService>()
            .UpsertAsync(
                Channel,
                new()
                {
                    Mode = mode,
                    Endpoint = $"ws://{host}:8001",
                    IsEnabled = enabled,
                }
            );

    private static void SeedObs(ServiceProvider provider, string host, int port)
    {
        ObsTestDbContext db = provider.GetRequiredService<ObsTestDbContext>();
        db.ObsConnections.Add(
            new()
            {
                BroadcasterId = Channel,
                Mode = "direct",
                IsEnabled = true,
                Host = host,
                Port = port,
            }
        );
        db.SaveChanges();
    }

    private static string SeedVts(ServiceProvider provider, string host, int port)
    {
        string endpoint = $"ws://{host}:{port}";
        VtsTestDbContext db = provider.GetRequiredService<VtsTestDbContext>();
        db.VtsConnections.Add(
            new()
            {
                BroadcasterId = Channel,
                Mode = "direct",
                IsEnabled = true,
                Endpoint = endpoint,
                PluginTokenCipher = "sealed",
                Status = "authorized",
            }
        );
        db.SaveChanges();
        return endpoint;
    }

    private static Task<VtsConnection> StoredVtsAsync(ServiceProvider provider) =>
        provider.GetRequiredService<VtsTestDbContext>().VtsConnections.SingleAsync();

    private static ServiceProvider Build(DeploymentMode mode)
    {
        ITokenProtector protector = Substitute.For<ITokenProtector>();
        protector
            .TryUnprotectAsync(
                Arg.Any<string?>(),
                Arg.Any<TokenProtectionContext>(),
                Arg.Any<CancellationToken>()
            )
            .Returns("opened");

        ServiceCollection services = new();
        services.AddSingleton(new DeploymentContext(mode));
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(protector);
        services.AddSingleton<RecordingEventBus>();
        services.AddSingleton<IEventBus>(p => p.GetRequiredService<RecordingEventBus>());
        services.AddSingleton<IObsSocketFactory, ClientObsSocketFactory>();

        services.AddSingleton(ObsTestDbContext.New());
        services.AddSingleton(VtsTestDbContext.New());
        services.AddSingleton<IObsConnectionService>(p => New<ObsConnectionService>(p, ObsDb(p)));
        services.AddSingleton<IVtsConnectionService>(p => New<VtsConnectionService>(p, VtsDb(p)));
        services.AddSingleton(Substitute.For<IObsBridgeRegistry>());
        services.AddSingleton(Substitute.For<IObsBridgePusher>());
        services.AddSingleton(new DetachedWork(NullLogger<DetachedWork>.Instance));
        services.AddSingleton<ObsBridgeCommandBook>();
        services.AddSingleton<ObsBridgeRoundTrip>();
        services.AddSingleton(p => New<BridgeVtsTransport>(p, ScopesOver(p, VtsDb(p))));
        services.AddSingleton<IVtsPluginAuthorizer>(p => New<VtsPluginAuthorizer>(p, VtsDb(p)));
        services.AddSingleton(p => New<DirectObsTransport>(p, ScopesOver(p, ObsDb(p))));
        services.AddSingleton(p => New<DirectVtsTransport>(p, ScopesOver(p, VtsDb(p))));
        return services.BuildServiceProvider();
    }

    private static T New<T>(IServiceProvider provider, object part) =>
        ActivatorUtilities.CreateInstance<T>(provider, part);

    private static IApplicationDbContext ObsDb(IServiceProvider provider) =>
        provider.GetRequiredService<ObsTestDbContext>();

    private static IApplicationDbContext VtsDb(IServiceProvider provider) =>
        provider.GetRequiredService<VtsTestDbContext>();

    // Each transport opens its own scope for the database and the secret, so each gets one over its own tables.
    private static IServiceScopeFactory ScopesOver(
        IServiceProvider provider,
        IApplicationDbContext db
    )
    {
        ServiceCollection services = new();
        services.AddSingleton(db);
        services.AddSingleton(provider.GetRequiredService<ITokenProtector>());
        services.AddSingleton(provider.GetRequiredService<DeploymentContext>());
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IObsConnectionService, ObsConnectionService>();
        services.AddSingleton<IVtsConnectionService, VtsConnectionService>();
        return services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
    }

    /// <summary>A real port on this machine that knows whether anything dialed it.</summary>
    private sealed class LoopbackPort : IDisposable
    {
        private readonly TcpListener _listener;

        public LoopbackPort()
        {
            _listener = TcpListener.Create(0);
            _listener.Start();
        }

        public int Number => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public bool WasDialed => _listener.Pending();

        // A real answer, because the HTTP client dials again when a connection closes without one.
        public async Task AnswerNotFoundAsync(CancellationToken ct)
        {
            using TcpClient client = await _listener.AcceptTcpClientAsync(ct);
            NetworkStream stream = client.GetStream();
            _ = await stream.ReadAsync(new byte[4096], ct);
            await stream.WriteAsync(
                "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray(),
                ct
            );
        }

        public void Dispose() => _listener.Dispose();
    }
}
