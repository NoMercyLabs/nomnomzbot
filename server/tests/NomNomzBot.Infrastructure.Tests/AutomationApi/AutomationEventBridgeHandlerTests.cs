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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.AutomationApi.Services;
using NomNomzBot.Domain.Obs.Events;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Supporters.Events;
using NomNomzBot.Infrastructure.AutomationApi.Events;
using NomNomzBot.Infrastructure.AutomationApi.Stream;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.AutomationApi;

/// <summary>
/// Proves the event bridge fan-out (automation-api.md D6): a public event reaches ONLY the sessions
/// that subscribed to its wire name AND hold scope <c>events</c> AND belong to the event's tenant —
/// and what reaches them is the PII-safe projection framed as an <c>event</c> op, never the raw
/// domain event. A session whose socket throws never breaks delivery to the others.
/// </summary>
public sealed class AutomationEventBridgeHandlerTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000f401");
    private static readonly Guid OtherChannel = Guid.Parse("0192a000-0000-7000-8000-00000000f402");

    private static AutomationSession Session(
        Guid broadcasterId,
        IReadOnlyList<string> scopes,
        string pattern,
        List<string> sink,
        bool throws = false
    )
    {
        AutomationSession session = new()
        {
            SessionId = Guid.NewGuid().ToString(),
            Principal = new(broadcasterId, Guid.NewGuid(), "t", scopes, null),
            SendAsync = (frame, _) =>
            {
                if (throws)
                    throw new InvalidOperationException("dead socket");
                sink.Add(frame);
                return Task.CompletedTask;
            },
            EndAsync = _ => Task.CompletedTask,
        };
        session.Subscribe([pattern]);
        return session;
    }

    private static AutomationEventBridgeHandler<TEvent> Handler<TEvent>(
        AutomationEventRegistry events,
        AutomationSessionRegistry sessions,
        IApplicationDbContext db
    )
        where TEvent : DomainEventBase
    {
        IAutomationTokenAuthenticator authenticator =
            Substitute.For<IAutomationTokenAuthenticator>();
        authenticator
            .IsStillValidAsync(Arg.Any<AutomationPrincipal>(), Arg.Any<CancellationToken>())
            .Returns(true);
        return new(
            events,
            sessions,
            authenticator,
            new(new(JsonSerializerDefaults.Web)),
            db,
            NullLogger<AutomationEventBridgeHandler<TEvent>>.Instance
        );
    }

    private static SupporterEventReceived Tip(Guid broadcasterId) =>
        new()
        {
            BroadcasterId = broadcasterId,
            SourceKey = "streamlabs",
            Kind = "tip",
            SupporterDisplayName = "GenerousViewer",
            SupporterUserId = Guid.NewGuid(),
            AmountMinor = 500,
            Currency = "EUR",
            IsRecurring = false,
            SupporterEventId = Guid.NewGuid(),
        };

    [Fact]
    public async Task Delivers_the_projection_only_to_matching_scoped_same_tenant_sessions()
    {
        AutomationSessionRegistry sessions = new();
        List<string> subscribed = [];
        List<string> wrongTenant = [];
        List<string> noScope = [];
        List<string> notSubscribed = [];
        List<string> afterDeadSocket = [];
        sessions.Register(Session(Channel, ["events"], "Supporter.Received", subscribed));
        sessions.Register(Session(OtherChannel, ["events"], "Supporter.Received", wrongTenant));
        sessions.Register(Session(Channel, ["invoke"], "Supporter.Received", noScope));
        sessions.Register(Session(Channel, ["events"], "Twitch.ChatMessage", notSubscribed));
        // A dead socket in the fan-out set must not break the healthy one registered after it.
        sessions.Register(Session(Channel, ["events"], "Supporter.Received", [], throws: true));
        sessions.Register(Session(Channel, ["events"], "*", afterDeadSocket));

        AutomationEventBridgeHandler<SupporterEventReceived> handler =
            Handler<SupporterEventReceived>(
                new AutomationEventRegistry([new SupporterReceivedEventDescriptor()]),
                sessions,
                Substitute.For<IApplicationDbContext>()
            );
        await handler.HandleAsync(Tip(Channel));

        subscribed.Should().HaveCount(1);
        afterDeadSocket.Should().HaveCount(1, "a throwing socket never breaks the fan-out");
        wrongTenant.Should().BeEmpty("events never cross tenants");
        noScope.Should().BeEmpty("the 'events' scope gates the stream");
        notSubscribed.Should().BeEmpty();

        JsonElement frame = JsonDocument.Parse(subscribed[0]).RootElement;
        frame.GetProperty("op").GetString().Should().Be("event");
        frame.GetProperty("type").GetString().Should().Be("Supporter.Received");
        frame.GetProperty("broadcasterId").GetString().Should().Be(OwnedIdCodec.Encode(Channel));
        JsonElement data = frame.GetProperty("data");
        data.GetProperty("supporterDisplayName").GetString().Should().Be("GenerousViewer");
        data.TryGetProperty("supporterUserId", out _)
            .Should()
            .BeFalse("the projection is PII-safe — internal ids never reach the wire");
    }

    [Fact]
    public async Task An_event_without_a_descriptor_is_never_sent()
    {
        AutomationSessionRegistry sessions = new();
        List<string> sink = [];
        sessions.Register(Session(Channel, ["events"], "*", sink));

        // The registry knows NO descriptor for this event type — default-deny.
        AutomationEventBridgeHandler<SupporterEventReceived> handler =
            Handler<SupporterEventReceived>(
                new AutomationEventRegistry([]),
                sessions,
                Substitute.For<IApplicationDbContext>()
            );
        await handler.HandleAsync(Tip(Channel));

        sink.Should().BeEmpty();
    }

    [Fact]
    public async Task An_obs_event_of_the_main_channel_reaches_a_key_of_a_linked_channel_under_its_own_id()
    {
        using LinkedChannelsDatabase database = new();
        await using AppDbContext db = database.NewContext();
        AutomationSessionRegistry sessions = new();
        List<string> linked = [];
        List<string> stranger = [];
        sessions.Register(
            Session(LinkedChannelsDatabase.YouTube, ["events"], "obs.streaming.changed", linked)
        );
        sessions.Register(
            Session(
                LinkedChannelsDatabase.UnlinkedYouTube,
                ["events"],
                "obs.streaming.changed",
                stranger
            )
        );

        await Handler<ObsStreamingStateChangedEvent>(
                new AutomationEventRegistry([new ObsStreamingStateAutomationEventDescriptor()]),
                sessions,
                db
            )
            .HandleAsync(new() { BroadcasterId = LinkedChannelsDatabase.Twitch, Active = true });

        stranger.Should().BeEmpty("events never cross streamers");
        JsonElement frame = JsonDocument.Parse(linked.Should().ContainSingle().Subject).RootElement;
        frame
            .GetProperty("broadcasterId")
            .GetString()
            .Should()
            .Be(OwnedIdCodec.Encode(LinkedChannelsDatabase.YouTube));
        frame.GetProperty("data").GetProperty("active").GetBoolean().Should().BeTrue();
    }
}
