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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Infrastructure.Rewards.EventHandlers;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Rewards;

/// <summary>
/// A cheer with spam text goes through the shared spam gate before anything of it runs: the gate gets the
/// viewer and the text, and a blocked cheer runs no configured response. A clean cheer, an anonymous cheer
/// (no viewer to judge) and a replay behave as before.
/// </summary>
public sealed class CheerEventHandlerSpamGateTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000d505");
    private const string Spam = "Cheer100 free viewers at spam.example";

    private static (
        CheerEventHandler Handler,
        IEventResponseExecutor Executor,
        IViewerTextSpamGate Gate
    ) Build(bool spam)
    {
        IEventResponseExecutor executor = Substitute.For<IEventResponseExecutor>();
        IViewerTextSpamGate gate = Substitute.For<IViewerTextSpamGate>();
        gate.BlocksAsync(Arg.Any<ViewerTextEntry>(), Arg.Any<CancellationToken>()).Returns(spam);
        ServiceProvider provider = new ServiceCollection()
            .AddSingleton<IApplicationDbContext>(AuthTestBuilder.NewContext())
            .AddSingleton(executor)
            .AddSingleton(Substitute.For<IHeldTextService>())
            .AddSingleton(gate)
            .BuildServiceProvider();
        CheerEventHandler handler = new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Substitute.For<IPipelineEngine>(),
            NullLogger<CheerEventHandler>.Instance
        );
        return (handler, executor, gate);
    }

    private static CheerEvent Cheer(bool anonymous = false) =>
        new()
        {
            BroadcasterId = Channel,
            UserId = "42",
            UserDisplayName = "Bit_Baron",
            Bits = 100,
            Message = Spam,
            IsAnonymous = anonymous,
        };

    [Fact]
    public async Task A_spam_cheer_runs_no_response_and_the_gate_got_the_viewer_and_text()
    {
        (CheerEventHandler handler, IEventResponseExecutor executor, IViewerTextSpamGate gate) =
            Build(true);

        await handler.HandleAsync(Cheer());

        executor.ReceivedCalls().Should().BeEmpty();
        await gate.Received(1)
            .BlocksAsync(
                Arg.Is<ViewerTextEntry>(entry =>
                    entry.BroadcasterId == Channel
                    && entry.PlatformUserId == "42"
                    && entry.DisplayName == "Bit_Baron"
                    && entry.Text == Spam
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_kick_gift_message_reaches_the_gate_as_a_kick_viewer()
    {
        (CheerEventHandler handler, IEventResponseExecutor _, IViewerTextSpamGate gate) = Build(
            true
        );
        CheerEvent kick = new()
        {
            BroadcasterId = Channel,
            Provider = AuthEnums.Platform.Kick,
            UserId = "kick:77",
            UserDisplayName = "Kick_Baron",
            Bits = 100,
            Message = Spam,
            IsAnonymous = false,
        };

        await handler.HandleAsync(kick);

        await gate.Received(1)
            .BlocksAsync(
                Arg.Is<ViewerTextEntry>(entry =>
                    entry.Provider == AuthEnums.Platform.Kick && entry.PlatformUserId == "kick:77"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_clean_cheer_still_runs_its_response()
    {
        (CheerEventHandler handler, IEventResponseExecutor executor, IViewerTextSpamGate _) = Build(
            false
        );

        await handler.HandleAsync(Cheer());

        executor.ReceivedCalls().Should().ContainSingle();
    }

    [Fact]
    public async Task An_anonymous_cheer_has_no_viewer_text_to_judge()
    {
        (CheerEventHandler handler, IEventResponseExecutor _, IViewerTextSpamGate gate) = Build(
            true
        );

        await handler.HandleAsync(Cheer(anonymous: true));

        await gate.DidNotReceiveWithAnyArgs().BlocksAsync(default!);
    }
}
