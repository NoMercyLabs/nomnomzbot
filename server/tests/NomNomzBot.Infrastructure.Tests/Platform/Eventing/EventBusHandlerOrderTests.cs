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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Platform.Eventing;

/// <summary>
/// S-MOD-ECHO-AFTER-FILTER: the handler order is set in code, not by registration or assembly-scan order. A
/// handler that declares a negative order runs first even when it is registered last.
/// </summary>
public sealed class EventBusHandlerOrderTests
{
    private sealed class Recorder(List<string> log, string name, int? order)
        : IEventHandler<ChatMessageReceivedEvent>,
            IOrderedEventHandler
    {
        public int Order => order ?? 0;

        public Task HandleAsync(
            ChatMessageReceivedEvent @event,
            CancellationToken cancellationToken = default
        )
        {
            log.Add(name);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task A_handler_with_a_negative_order_runs_first_even_when_registered_last()
    {
        List<string> log = [];
        ServiceCollection services = new();
        services.AddSingleton<IEventHandler<ChatMessageReceivedEvent>>(
            new Recorder(log, "commands", null)
        );
        services.AddSingleton<IEventHandler<ChatMessageReceivedEvent>>(
            new Recorder(log, "other", null)
        );
        services.AddSingleton<IEventHandler<ChatMessageReceivedEvent>>(
            new Recorder(log, "filter", -100)
        );
        IChannelOnboardingGate gate = Substitute.For<IChannelOnboardingGate>();
        gate.IsClosedAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(false);
        EventBus bus = new(
            services.BuildServiceProvider(),
            NullLogger<EventBus>.Instance,
            new EventLogger(NullLogger<EventLogger>.Instance),
            gate,
            TimeProvider.System,
            new DetachedWork(NullLogger<DetachedWork>.Instance)
        );

        await bus.PublishAsync(
            new ChatMessageReceivedEvent
            {
                MessageId = "msg-1",
                BroadcasterId = Guid.CreateVersion7(),
                TwitchBroadcasterId = "tw-1",
                UserId = "viewer-1",
                UserDisplayName = "Viewer",
                UserLogin = "viewer",
                Message = "!hello",
                Fragments = [],
                Badges = [],
                IsSubscriber = false,
                IsVip = false,
                IsModerator = false,
                IsBroadcaster = false,
            }
        );

        log.Should().Equal("filter", "commands", "other");
    }
}
