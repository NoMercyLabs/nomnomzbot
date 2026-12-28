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
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Clients;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Domain.Obs.Entities;
using NomNomzBot.Domain.Obs.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Vts.Events;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Obs.Bridge;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Security;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// obs-control.md §4/§7 — on connect, <see cref="OBSRelayHub"/> must hand the bridge everything its LOCAL OBS
/// leg needs to open the right socket: the channel's OBS-WS password (already covered) AND the channel's
/// configured port. Before this the bridge page hardcoded <c>ws://127.0.0.1:4455</c> — a streamer who moved
/// OBS-WS off its default port could never be reached, silently, with the bridge reporting "connected" while
/// every local command failed "OBS connection closed". <see cref="OBSRelayHub.OnConnectedAsync"/> resolves the
/// row by <c>BridgeToken</c>, so a non-default <see cref="ObsConnection.Port"/> must ride the SAME
/// <c>SetObsCredentials</c> push as the password.
/// </summary>
public sealed class OBSRelayHubTests
{
    private static readonly Guid Broadcaster = Guid.Parse("0192b000-0000-7000-8000-0000000ff0b5");
    private const string Token = "obs-bridge-token";

    private sealed record Fixture(
        OBSRelayHub Hub,
        IOBSRelayClient Caller,
        HubCallerContext Context,
        IObsBridgeRegistry Registry,
        IEventBus Bus
    )
    {
        /// <summary>The current address form: the page reads <c>#token=</c> and sends it as the first message.</summary>
        public async Task ConnectAsync()
        {
            await Hub.OnConnectedAsync();
            await Hub.Authenticate(Token);
        }
    }

    private static Fixture Build(ObsRelayHubTestDbContext db, IObsConnectionService connections) =>
        Build(db, connections, new FakeTimeProvider());

    private static Fixture Build(
        ObsRelayHubTestDbContext db,
        IObsConnectionService connections,
        TimeProvider clock,
        string query = ""
    )
    {
        HubCallerContext context = Substitute.For<HubCallerContext>();
        context.ConnectionId.Returns("bridge-conn");
        DefaultHttpContext http = new();
        http.Request.QueryString = new(query);
        context.GetHttpContext().Returns(http);

        IObsBridgeRegistry registry = Substitute.For<IObsBridgeRegistry>();
        IOBSRelayClient caller = Substitute.For<IOBSRelayClient>();
        IHubCallerClients<IOBSRelayClient> clients = Substitute.For<
            IHubCallerClients<IOBSRelayClient>
        >();
        clients.Caller.Returns(caller);

        IEventBus bus = Substitute.For<IEventBus>();
        OBSRelayHub hub = new(
            db,
            registry,
            connections,
            new(),
            new(
                bus,
                new DetachedWork(NullLogger<DetachedWork>.Instance),
                NullLogger<ObsBridgeEvents>.Instance
            ),
            clock,
            NullLogger<OBSRelayHub>.Instance,
            new()
        )
        {
            Context = context,
            Clients = clients,
        };
        return new(hub, caller, context, registry, bus);
    }

    [Fact]
    public async Task OnConnectedAsync_delivers_the_channels_configured_port_alongside_the_password()
    {
        using ObsRelayHubTestDbContext db = ObsRelayHubTestDbContext.New();
        db.ObsConnections.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                Mode = "bridge",
                BridgeTokenHash = BridgeTokenSeal.Hash(Token),
                IsEnabled = true,
                Port = 4456, // a streamer who moved OBS-WS off the 4455 default
            }
        );
        await db.SaveChangesAsync();

        IObsConnectionService connections = Substitute.For<IObsConnectionService>();
        connections
            .GetPasswordForTransportAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns((string?)null);
        Fixture f = Build(db, connections);

        await f.ConnectAsync();

        await f.Caller.Received(1).SetObsCredentials(null, 4456, Arg.Any<int>());
    }

    [Fact]
    public async Task A_source_set_up_before_the_deploy_connects_by_its_hash_after_the_backfill()
    {
        using ObsRelayHubTestDbContext db = ObsRelayHubTestDbContext.New();
        db.ObsConnections.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                Mode = "bridge",
                BridgeToken = Token,
                IsEnabled = true,
            }
        );
        await db.SaveChangesAsync();

        await new ObsBridgeTokenBackfillSeeder(db).SeedAsync();
        ObsConnection row = await db.ObsConnections.SingleAsync();
        row.BridgeToken = null; // the follow-up deploy empties the plain column
        await db.SaveChangesAsync();
        Fixture f = Build(db, Substitute.For<IObsConnectionService>());

        await f.ConnectAsync();

        f.Context.DidNotReceive().Abort();
        await f
            .Registry.Received(1)
            .RegisterAsync(
                Broadcaster,
                "bridge-conn",
                Arg.Any<DateTime>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task The_hub_never_matches_the_plain_column_so_it_can_be_emptied()
    {
        using ObsRelayHubTestDbContext db = ObsRelayHubTestDbContext.New();
        db.ObsConnections.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                Mode = "bridge",
                BridgeToken = Token,
                IsEnabled = true,
            }
        );
        await db.SaveChangesAsync();
        Fixture f = Build(db, Substitute.For<IObsConnectionService>());

        await f.ConnectAsync();

        f.Context.Received(1).Abort();
        f.Registry.ReceivedCalls().Should().BeEmpty();
    }

    [Theory]
    [InlineData(14, true)]
    [InlineData(16, false)]
    public async Task A_rotated_token_connects_for_15_minutes_and_is_refused_after(
        int minutesLater,
        bool connects
    )
    {
        FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero));
        using ObsRelayHubTestDbContext db = ObsRelayHubTestDbContext.New();
        db.ObsConnections.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                Mode = "bridge",
                BridgeTokenHash = BridgeTokenSeal.Hash("the-new-token"),
                PreviousBridgeTokenHash = BridgeTokenSeal.Hash(Token),
                PreviousBridgeTokenExpiresAt = clock.GetUtcNow().UtcDateTime.AddMinutes(15),
                IsEnabled = true,
            }
        );
        await db.SaveChangesAsync();
        clock.Advance(TimeSpan.FromMinutes(minutesLater));
        Fixture f = Build(db, Substitute.For<IObsConnectionService>(), clock);

        await f.ConnectAsync();

        int registrations = f
            .Registry.ReceivedCalls()
            .Count(call => call.GetMethodInfo().Name == nameof(IObsBridgeRegistry.RegisterAsync));
        registrations.Should().Be(connects ? 1 : 0);
        f.Context.Received(connects ? 0 : 1).Abort();
    }

    [Fact]
    public async Task OnConnectedAsync_falls_back_to_the_ObsWs_default_port_when_none_is_configured()
    {
        using ObsRelayHubTestDbContext db = ObsRelayHubTestDbContext.New();
        db.ObsConnections.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                Mode = "bridge",
                BridgeTokenHash = BridgeTokenSeal.Hash(Token),
                IsEnabled = true,
                Port = null,
            }
        );
        await db.SaveChangesAsync();

        IObsConnectionService connections = Substitute.For<IObsConnectionService>();
        connections
            .GetPasswordForTransportAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns((string?)null);
        Fixture f = Build(db, connections);

        await f.ConnectAsync();

        await f.Caller.Received(1).SetObsCredentials(null, 4455, Arg.Any<int>());
    }

    [Fact]
    public async Task OnConnectedAsync_delivers_the_channels_saved_event_mask_for_the_bridge_identify()
    {
        using ObsRelayHubTestDbContext db = ObsRelayHubTestDbContext.New();
        db.ObsConnections.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                Mode = "bridge",
                BridgeTokenHash = BridgeTokenSeal.Hash(Token),
                IsEnabled = true,
                EventSubscriptionsMask = 4 | 64, // Scenes + Outputs only
            }
        );
        await db.SaveChangesAsync();
        IObsConnectionService connections = Substitute.For<IObsConnectionService>();
        connections
            .GetPasswordForTransportAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns((string?)null);
        Fixture f = Build(db, connections);

        await f.ConnectAsync();

        await f.Caller.Received(1).SetObsCredentials(null, 4455, 4 | 64);
    }

    [Fact]
    public async Task Only_the_leader_bridge_publishes_a_forwarded_obs_or_vts_event()
    {
        using ObsRelayHubTestDbContext db = ObsRelayHubTestDbContext.New();
        db.ObsConnections.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                Mode = "bridge",
                BridgeTokenHash = BridgeTokenSeal.Hash(Token),
                IsEnabled = true,
            }
        );
        await db.SaveChangesAsync();
        Fixture f = Build(db, Substitute.For<IObsConnectionService>());
        await f.ConnectAsync();

        f.Registry.GetLeaderAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns("another-bridge");
        await f.Hub.ForwardObsEvent("CurrentProgramSceneChanged", "{}");
        await f.Hub.ForwardVtsEvent("ModelLoadedEvent", "{}");
        f.Bus.ReceivedCalls()
            .Should()
            .BeEmpty("a non-leader bridge would publish every event twice");

        f.Registry.GetLeaderAsync(Broadcaster, Arg.Any<CancellationToken>()).Returns("bridge-conn");
        await f.Hub.ForwardObsEvent("CurrentProgramSceneChanged", """{"sceneName":"Game"}""");

        await f
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<ObsEventReceivedEvent>(e =>
                    e.BroadcasterId == Broadcaster
                    && e.ObsEventType == "CurrentProgramSceneChanged"
                    && e.DataJson == """{"sceneName":"Game"}"""
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData("bridge", true, "HotkeyTriggeredEvent", 1)]
    [InlineData("bridge", true, "ModelMovedEvent", 0)]
    [InlineData("bridge", false, "HotkeyTriggeredEvent", 0)]
    [InlineData("direct", true, "HotkeyTriggeredEvent", 0)]
    public async Task A_vts_event_from_the_bridge_fires_only_when_the_channel_chose_it(
        string vtsMode,
        bool vtsEnabled,
        string eventType,
        int published
    )
    {
        using ObsRelayHubTestDbContext db = ObsRelayHubTestDbContext.New();
        db.ObsConnections.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                Mode = "bridge",
                BridgeTokenHash = BridgeTokenSeal.Hash(Token),
                IsEnabled = true,
            }
        );
        db.VtsConnections.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                Mode = vtsMode,
                IsEnabled = vtsEnabled,
            }
        );
        await db.SaveChangesAsync();
        Fixture f = Build(db, Substitute.For<IObsConnectionService>());
        await f.ConnectAsync();
        f.Registry.GetLeaderAsync(Broadcaster, Arg.Any<CancellationToken>()).Returns("bridge-conn");

        await f.Hub.ForwardVtsEvent(eventType, """{"hotkeyName":"Wave"}""");

        await f
            .Bus.Received(published)
            .PublishAsync(
                Arg.Is<VtsEventReceived>(e =>
                    e.BroadcasterId == Broadcaster
                    && e.EventType == eventType
                    && e.PayloadJson == """{"hotkeyName":"Wave"}"""
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Only_the_leader_bridge_tells_the_channel_that_obs_opened()
    {
        using ObsRelayHubTestDbContext db = ObsRelayHubTestDbContext.New();
        db.ObsConnections.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                Mode = "bridge",
                BridgeTokenHash = BridgeTokenSeal.Hash(Token),
                IsEnabled = true,
            }
        );
        await db.SaveChangesAsync();
        Fixture f = Build(db, Substitute.For<IObsConnectionService>());
        await f.Hub.ObsReady();
        await f.ConnectAsync();
        f.Registry.GetStatusAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns(new ObsBridgeStatusDto(2, true, null));

        f.Registry.GetLeaderAsync(Broadcaster, Arg.Any<CancellationToken>())
            .Returns("another-bridge");
        await f.Hub.ObsReady();
        f.Bus.ReceivedCalls().Should().BeEmpty("only the leader's OBS runs the channel's commands");

        f.Registry.GetLeaderAsync(Broadcaster, Arg.Any<CancellationToken>()).Returns("bridge-conn");
        await f.Hub.ObsReady();

        await f
            .Bus.Received(1)
            .PublishAsync(
                Arg.Is<ObsBridgeStateChangedEvent>(e =>
                    e.BroadcasterId == Broadcaster && e.InstanceCount == 2 && e.HasLeader
                ),
                Arg.Any<CancellationToken>()
            );
    }

    // A bridge's calls run one at a time: a call that waits for its handlers keeps the answers they need outside.
    [Fact]
    public async Task A_forwarded_event_does_not_wait_for_its_handlers_and_the_next_one_keeps_its_turn()
    {
        using ObsRelayHubTestDbContext db = ObsRelayHubTestDbContext.New();
        db.ObsConnections.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                Mode = "bridge",
                BridgeTokenHash = BridgeTokenSeal.Hash(Token),
                IsEnabled = true,
            }
        );
        await db.SaveChangesAsync();
        Fixture f = Build(db, Substitute.For<IObsConnectionService>());
        await f.ConnectAsync();
        f.Registry.GetLeaderAsync(Broadcaster, Arg.Any<CancellationToken>()).Returns("bridge-conn");
        TaskCompletionSource firstHandler = new();
        TaskCompletionSource secondStarted = new();
        List<string> started = [];
        f.Bus.PublishAsync(Arg.Any<ObsEventReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                started.Add(call.Arg<ObsEventReceivedEvent>().ObsEventType);
                if (started.Count == 1)
                    return firstHandler.Task;
                secondStarted.SetResult();
                return Task.CompletedTask;
            });

        await f
            .Hub.ForwardObsEvent("InputSettingsChanged", "{}")
            .WaitAsync(TimeSpan.FromSeconds(10));
        await f
            .Hub.ForwardObsEvent("CurrentProgramSceneChanged", "{}")
            .WaitAsync(TimeSpan.FromSeconds(10));
        started.Should().Equal("InputSettingsChanged");

        firstHandler.SetResult();
        await secondStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        started.Should().Equal("InputSettingsChanged", "CurrentProgramSceneChanged");
    }

    [Fact]
    public async Task A_connection_without_a_token_waits_for_its_first_message_and_a_wrong_token_is_cut_off()
    {
        using ObsRelayHubTestDbContext db = ObsRelayHubTestDbContext.New();
        db.ObsConnections.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                Mode = "bridge",
                BridgeTokenHash = BridgeTokenSeal.Hash(Token),
                IsEnabled = true,
            }
        );
        await db.SaveChangesAsync();
        Fixture f = Build(db, Substitute.For<IObsConnectionService>());

        await f.Hub.OnConnectedAsync();
        f.Context.DidNotReceive().Abort();
        f.Registry.ReceivedCalls().Should().BeEmpty("nothing registers before the token arrives");

        await f.Hub.Authenticate("not-the-token");

        f.Context.Received(1).Abort();
        f.Registry.ReceivedCalls().Should().BeEmpty();
    }

    [Theory]
    [InlineData(59, true)]
    [InlineData(61, false)]
    public async Task The_old_query_address_works_for_60_days_and_is_refused_after(
        int daysLater,
        bool connects
    )
    {
        FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero));
        using ObsRelayHubTestDbContext db = ObsRelayHubTestDbContext.New();
        db.ObsConnections.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                Mode = "bridge",
                BridgeTokenHash = BridgeTokenSeal.Hash(Token),
                IsEnabled = true,
                // What the migration sets on every row that had a token at deploy time.
                LegacyBridgeAddressAllowedUntil = clock.GetUtcNow().UtcDateTime.AddDays(60),
            }
        );
        await db.SaveChangesAsync();
        clock.Advance(TimeSpan.FromDays(daysLater));
        Fixture f = Build(db, Substitute.For<IObsConnectionService>(), clock, "?token=" + Token);

        await f.Hub.OnConnectedAsync();

        int registrations = f
            .Registry.ReceivedCalls()
            .Count(call => call.GetMethodInfo().Name == nameof(IObsBridgeRegistry.RegisterAsync));
        registrations.Should().Be(connects ? 1 : 0);
        f.Context.Received(connects ? 0 : 1).Abort();
        ObsConnection row = await db.ObsConnections.AsNoTracking().SingleAsync();
        row.LegacyBridgeAddressLastUsedAt.Should()
            .Be(connects ? clock.GetUtcNow().UtcDateTime : null, "the page shows a notice");
    }

    [Fact]
    public async Task A_new_address_is_never_accepted_in_the_old_query_form()
    {
        using ObsRelayHubTestDbContext db = ObsRelayHubTestDbContext.New();
        db.ObsConnections.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                Mode = "bridge",
                BridgeTokenHash = BridgeTokenSeal.Hash(Token),
                IsEnabled = true,
            }
        );
        await db.SaveChangesAsync();
        Fixture f = Build(
            db,
            Substitute.For<IObsConnectionService>(),
            new FakeTimeProvider(),
            "?token=" + Token
        );

        await f.Hub.OnConnectedAsync();

        f.Context.Received(1).Abort();
        f.Registry.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task A_connect_by_the_new_form_clears_the_old_address_notice()
    {
        FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero));
        using ObsRelayHubTestDbContext db = ObsRelayHubTestDbContext.New();
        db.ObsConnections.Add(
            new()
            {
                BroadcasterId = Broadcaster,
                Mode = "bridge",
                BridgeTokenHash = BridgeTokenSeal.Hash(Token),
                IsEnabled = true,
                LegacyBridgeAddressAllowedUntil = clock.GetUtcNow().UtcDateTime.AddDays(60),
                LegacyBridgeAddressLastUsedAt = clock.GetUtcNow().UtcDateTime,
            }
        );
        await db.SaveChangesAsync();
        Fixture f = Build(db, Substitute.For<IObsConnectionService>(), clock);

        await f.ConnectAsync();

        ObsConnection row = await db.ObsConnections.AsNoTracking().SingleAsync();
        row.LegacyBridgeAddressLastUsedAt.Should().BeNull();
    }
}
