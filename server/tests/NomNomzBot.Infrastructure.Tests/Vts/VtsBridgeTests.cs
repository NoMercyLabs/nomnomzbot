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

using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Application.Vts.Dtos;
using NomNomzBot.Application.Vts.Services;
using NomNomzBot.Domain.Vts.Events;
using NomNomzBot.Infrastructure.Obs.Bridge;
using NomNomzBot.Infrastructure.Obs.Transport;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Vts;
using NomNomzBot.Infrastructure.Vts.Transport;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Vts;

/// <summary>
/// Proves the shared-relay VTS leg (vtube-studio.md D1): a bridge-mode command rides the SAME
/// election/pusher/command-book as OBS with a <c>vts_request</c> payload kind and hands back the raw
/// data JSON; no leader → <c>VTS_BRIDGE_OFFLINE</c> and nothing pushes; and the Mode router selects
/// bridge vs direct off the stored row, failing closed <c>VTS_DISABLED</c> without one.
/// </summary>
public sealed class VtsBridgeTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000fc01");
    private static readonly DateTime T0 = new(2026, 7, 17, 15, 0, 0, DateTimeKind.Utc);

    private sealed class FakeCache : ICacheService
    {
        private readonly Dictionary<string, object> _store = [];

        public Task<T?> GetAsync<T>(string key, CancellationToken ct = default) =>
            Task.FromResult(_store.TryGetValue(key, out object? value) ? (T?)value : default);

        public Task SetAsync<T>(
            string key,
            T value,
            TimeSpan? expiry = null,
            CancellationToken ct = default
        )
        {
            _store[key] = value!;
            return Task.CompletedTask;
        }

        public Task RemoveAsync(string key, CancellationToken ct = default)
        {
            _store.Remove(key);
            return Task.CompletedTask;
        }

        public Task<bool> ExistsAsync(string key, CancellationToken ct = default) =>
            Task.FromResult(_store.ContainsKey(key));
    }

    [Fact]
    public async Task A_bridge_command_rides_the_shared_relay_with_the_vts_kind_and_returns_raw_data()
    {
        ObsBridgeRegistry registry = new(
            new FakeCache(),
            new RecordingEventBus(),
            new FakeTimeProvider()
        );
        await registry.RegisterAsync(Channel, "leader-conn", T0);

        ObsBridgeCommandBook commands = new();
        IObsBridgePusher pusher = Substitute.For<IObsBridgePusher>();
        string? pushedPayload = null;
        pusher
            .PushExecuteAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci =>
            {
                pushedPayload = ci.ArgAt<string>(2);
                commands.Complete(
                    Channel,
                    ci.ArgAt<Guid>(1),
                    new(true, """{ "modelID": "m1" }""", null)
                );
                return Task.CompletedTask;
            });

        BridgeVtsTransport transport = new(
            new ObsBridgeRoundTrip(
                registry,
                pusher,
                commands,
                new FakeTimeProvider(),
                NullLogger<ObsBridgeRoundTrip>.Instance
            ),
            ScopeFor(VtsTestDbContext.New()),
            new RecordingEventBus(),
            new FakeTimeProvider()
        );
        Result<string> result = await transport.RequestAsync(
            Channel,
            "ModelLoadRequest",
            """{ "modelID": "m1" }"""
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Should().Contain("m1");
        JsonElement payload = JsonDocument.Parse(pushedPayload!).RootElement;
        payload.GetProperty("kind").GetString().Should().Be("vts_request");
        payload.GetProperty("requestType").GetString().Should().Be("ModelLoadRequest");
    }

    private static IServiceScopeFactory ScopeFor(VtsTestDbContext db)
    {
        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(db);
        return services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
    }

    [Theory]
    [InlineData(true, null, "unauthorized", "connected")]
    [InlineData(false, """{"linkDown":true}""", "connected", "error")]
    [InlineData(false, null, "connected", "connected")]
    public async Task A_bridge_answer_sets_the_link_status_and_tells_the_dashboard_of_a_change(
        bool ok,
        string? data,
        string before,
        string after
    )
    {
        VtsTestDbContext db = VtsTestDbContext.New();
        db.VtsConnections.Add(
            new()
            {
                BroadcasterId = Channel,
                Mode = "bridge",
                IsEnabled = true,
                Status = before,
            }
        );
        db.SaveChanges();
        ObsBridgeRegistry registry = new(
            new FakeCache(),
            new RecordingEventBus(),
            new FakeTimeProvider()
        );
        await registry.RegisterAsync(Channel, "leader-conn", T0);
        ObsBridgeCommandBook commands = new();
        IObsBridgePusher pusher = Substitute.For<IObsBridgePusher>();
        pusher
            .PushExecuteAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci =>
            {
                commands.Complete(Channel, ci.ArgAt<Guid>(1), new(ok, data, "refused"));
                return Task.CompletedTask;
            });
        RecordingEventBus bus = new();
        BridgeVtsTransport transport = new(
            new ObsBridgeRoundTrip(
                registry,
                pusher,
                commands,
                new FakeTimeProvider(),
                NullLogger<ObsBridgeRoundTrip>.Instance
            ),
            ScopeFor(db),
            bus,
            new FakeTimeProvider()
        );

        await transport.RequestAsync(Channel, "APIStateRequest", null);
        await transport.RequestAsync(Channel, "APIStateRequest", null);

        db.VtsConnections.Single().Status.Should().Be(after);
        bus.Published.OfType<VtsStatusChangedEvent>()
            .Select(changed => changed.Status)
            .Should()
            .Equal(before == after ? [] : [after]);
    }

    [Fact]
    public async Task Authorize_over_the_bridge_waits_for_the_streamer_and_keeps_the_leader()
    {
        VtsTestDbContext db = VtsTestDbContext.New();
        db.VtsConnections.Add(
            new()
            {
                BroadcasterId = Channel,
                Mode = "bridge",
                IsEnabled = true,
                Status = "unauthorized",
            }
        );
        db.SaveChanges();
        FakeTimeProvider clock = new();
        ObsBridgeRegistry registry = new(new FakeCache(), new RecordingEventBus(), clock);
        await registry.RegisterAsync(Channel, "leader-conn", T0);
        ObsBridgeCommandBook commands = new();
        TaskCompletionSource<(Guid Command, string Payload)> pushed = new();
        IObsBridgePusher pusher = Substitute.For<IObsBridgePusher>();
        pusher
            .PushExecuteAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci =>
            {
                pushed.TrySetResult((ci.ArgAt<Guid>(1), ci.ArgAt<string>(2)));
                return Task.CompletedTask;
            });
        IObsSocketFactory sockets = Substitute.For<IObsSocketFactory>();
        VtsPluginAuthorizer authorizer = new(
            sockets,
            db,
            Substitute.For<IVtsConnectionService>(),
            clock,
            NullLogger<VtsPluginAuthorizer>.Instance,
            new(
                new(registry, pusher, commands, clock, NullLogger<ObsBridgeRoundTrip>.Instance),
                ScopeFor(db),
                new RecordingEventBus(),
                clock
            )
        );

        Task<Result> approval = authorizer.AuthorizeAsync(Channel);
        (Guid command, string payload) = await pushed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        // Longer than an ordinary command may take: the streamer is still reaching for the popup.
        clock.Advance(TimeSpan.FromSeconds(30));
        commands.Complete(Channel, command, new(true, """{ "active": true }""", null));
        Result result = await approval.WaitAsync(TimeSpan.FromSeconds(10));

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        JsonDocument
            .Parse(payload)
            .RootElement.GetProperty("requestType")
            .GetString()
            .Should()
            .Be("APIStateRequest");
        (await registry.GetLeaderAsync(Channel)).Should().Be("leader-conn");
        db.VtsConnections.Single().Status.Should().Be("connected");
        sockets.ReceivedCalls().Should().BeEmpty("the bot never dials in bridge mode");
    }

    [Fact]
    public async Task The_lists_load_over_the_bridge_and_every_command_names_the_chosen_events()
    {
        VtsTestDbContext db = VtsTestDbContext.New();
        db.VtsConnections.Add(
            new()
            {
                BroadcasterId = Channel,
                Mode = "bridge",
                IsEnabled = true,
                Status = "unauthorized",
                EventSubscriptionsMask = 1 | 16,
            }
        );
        db.SaveChanges();
        ObsBridgeRegistry registry = new(
            new FakeCache(),
            new RecordingEventBus(),
            new FakeTimeProvider()
        );
        await registry.RegisterAsync(Channel, "leader-conn", T0);
        ObsBridgeCommandBook commands = new();
        List<JsonElement> payloads = [];
        IObsBridgePusher pusher = Substitute.For<IObsBridgePusher>();
        pusher
            .PushExecuteAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(ci =>
            {
                JsonElement payload = JsonDocument.Parse(ci.ArgAt<string>(2)).RootElement;
                payloads.Add(payload);
                string answer = payload.GetProperty("requestType").GetString() switch
                {
                    "HotkeysInCurrentModelRequest" =>
                        """{ "availableHotkeys": [ { "hotkeyID": "h1", "name": "Wave" } ] }""",
                    "ExpressionStateRequest" =>
                        """{ "expressions": [ { "file": "happy.exp3.json" } ] }""",
                    _ => "{}",
                };
                commands.Complete(Channel, ci.ArgAt<Guid>(1), new(true, answer, null));
                return Task.CompletedTask;
            });
        VtsControlService control = new(
            new BridgeVtsTransport(
                new(
                    registry,
                    pusher,
                    commands,
                    new FakeTimeProvider(),
                    NullLogger<ObsBridgeRoundTrip>.Instance
                ),
                ScopeFor(db),
                new RecordingEventBus(),
                new FakeTimeProvider()
            )
        );

        Result<VtsModelInventory> inventory = await control.GetInventoryAsync(Channel);

        inventory.IsSuccess.Should().BeTrue(inventory.ErrorMessage);
        inventory.Value.Hotkeys.Select(hotkey => hotkey.Name).Should().Equal("Wave");
        inventory.Value.Expressions.Should().Equal("happy.exp3.json");
        payloads
            .Should()
            .NotBeEmpty()
            .And.AllSatisfy(payload =>
                payload
                    .GetProperty("events")
                    .EnumerateArray()
                    .Select(name => name.GetString())
                    .Should()
                    .Equal("ModelLoadedEvent", "HotkeyTriggeredEvent")
            );
        db.VtsConnections.Single().Status.Should().Be("connected", "the tabs open on this");
    }

    [Fact]
    public async Task No_leader_is_VTS_BRIDGE_OFFLINE_and_nothing_pushes()
    {
        IObsBridgePusher pusher = Substitute.For<IObsBridgePusher>();
        BridgeVtsTransport transport = new(
            new ObsBridgeRoundTrip(
                new ObsBridgeRegistry(
                    new FakeCache(),
                    new RecordingEventBus(),
                    new FakeTimeProvider()
                ),
                pusher,
                new(),
                new FakeTimeProvider(),
                NullLogger<ObsBridgeRoundTrip>.Instance
            ),
            ScopeFor(VtsTestDbContext.New()),
            new RecordingEventBus(),
            new FakeTimeProvider()
        );

        Result<string> result = await transport.RequestAsync(Channel, "ModelLoadRequest", "{}");

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VTS_BRIDGE_OFFLINE");
        await pusher
            .DidNotReceive()
            .PushExecuteAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task The_router_selects_by_mode_and_fails_closed_when_disabled()
    {
        VtsTestDbContext db = VtsTestDbContext.New();
        IServiceScopeFactory scopeFactory = ScopeFor(db);

        // Bridge mode with no leader: the router reaches the BRIDGE transport (its offline code).
        db.VtsConnections.Add(
            new()
            {
                BroadcasterId = Channel,
                Mode = "bridge",
                IsEnabled = true,
            }
        );
        db.SaveChanges();

        BridgeVtsTransport bridge = new(
            new ObsBridgeRoundTrip(
                new ObsBridgeRegistry(
                    new FakeCache(),
                    new RecordingEventBus(),
                    new FakeTimeProvider()
                ),
                Substitute.For<IObsBridgePusher>(),
                new(),
                new FakeTimeProvider(),
                NullLogger<ObsBridgeRoundTrip>.Instance
            ),
            scopeFactory,
            new RecordingEventBus(),
            new FakeTimeProvider()
        );
        DirectVtsTransport direct = new(
            Substitute.For<IObsSocketFactory>(),
            scopeFactory,
            new RecordingEventBus(),
            new FakeTimeProvider(),
            new DetachedWork(NullLogger<DetachedWork>.Instance),
            NullLogger<DirectVtsTransport>.Instance
        );
        VtsTransportRouter router = new(direct, bridge, scopeFactory);

        Result<string> viaBridge = await router.RequestAsync(Channel, "ModelLoadRequest", "{}");
        viaBridge.ErrorCode.Should().Be("VTS_BRIDGE_OFFLINE", "bridge mode routed to the bridge");

        // No row for another channel: fail closed before any transport.
        Result<string> disabled = await router.RequestAsync(
            Guid.NewGuid(),
            "ModelLoadRequest",
            "{}"
        );
        disabled.ErrorCode.Should().Be("VTS_DISABLED");
    }
}
