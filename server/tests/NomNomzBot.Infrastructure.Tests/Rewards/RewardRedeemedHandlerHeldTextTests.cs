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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Rewards.Entities;
using NomNomzBot.Domain.Rewards.Events;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Rewards;

/// <summary>
/// A "speaks via TTS" reward through the real redemption handler: text the held-text check reports as held
/// (AutoMod holds it, or a moderator denied it) is never handed to the TTS dispatch. The check itself runs
/// against a real queue table in <c>HeldTextServiceTests</c>; this harness' database context has no queue
/// table, so the check is the one faked part here, and the call it receives is asserted.
/// </summary>
public sealed class RewardRedeemedHandlerHeldTextTests
{
    private const string Typed = "Ebola Ebola bola";

    private static async Task<(
        RewardRedeemedHandlerTests.Harness H,
        IHeldTextService Held
    )> BuildAsync(bool held)
    {
        IHeldTextService heldText = Substitute.For<IHeldTextService>();
        heldText
            .IsTextHeldAsync(
                RewardRedeemedHandlerTests.Channel,
                RewardRedeemedHandlerTests.ViewerTwitchId,
                Typed,
                Arg.Any<CancellationToken>(),
                Arg.Any<DateTimeOffset?>()
            )
            .Returns(held);
        RewardRedeemedHandlerTests.Harness h = RewardRedeemedHandlerTests.Build(
            configure: services => services.AddSingleton(heldText)
        );
        h.Executor.RunByHandAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<Dictionary<string, string>>(),
                EventResponseRun.Replay,
                Arg.Any<CancellationToken>()
            )
            .Returns(EventResponseOutcome.None);
        h.Db.Rewards.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = RewardRedeemedHandlerTests.Channel,
                Title = "Text-to-Speech Message",
                TwitchRewardId = "tw-held-1",
                SpeaksViaTts = true,
            }
        );
        await h.Db.SaveChangesAsync();
        return (h, heldText);
    }

    private static RewardRedeemedEvent Redemption() =>
        new()
        {
            BroadcasterId = RewardRedeemedHandlerTests.Channel,
            RewardId = "tw-held-1",
            RewardTitle = "Text-to-Speech Message",
            RedemptionId = "redemption-held-1",
            UserId = RewardRedeemedHandlerTests.ViewerTwitchId,
            UserDisplayName = "Viewer",
            Cost = 100,
            UserInput = Typed,
        };

    private static List<TtsSpeakRequest> Spoken(RewardRedeemedHandlerTests.Harness h) =>
        h
            .Tts.ReceivedCalls()
            .Where(call =>
                call.GetMethodInfo().Name == nameof(ITtsDispatchService.RequestSpeakAsync)
            )
            .Select(call => (TtsSpeakRequest)call.GetArguments()[0]!)
            .ToList();

    [Fact]
    public async Task A_held_text_is_not_spoken_and_the_outcome_counts_no_speech()
    {
        (RewardRedeemedHandlerTests.Harness h, IHeldTextService held) = await BuildAsync(true);

        EventResponseOutcome outcome = await h.Handler.ReplayAsync(
            Redemption(),
            CancellationToken.None
        );

        Spoken(h).Should().BeEmpty();
        outcome.TtsQueued.Should().Be(0);
        await held.Received(1)
            .IsTextHeldAsync(
                RewardRedeemedHandlerTests.Channel,
                RewardRedeemedHandlerTests.ViewerTwitchId,
                Typed,
                Arg.Any<CancellationToken>(),
                Arg.Any<DateTimeOffset?>()
            );
    }

    [Fact]
    public async Task A_text_that_is_not_held_is_spoken_exactly_as_typed()
    {
        (RewardRedeemedHandlerTests.Harness h, IHeldTextService held) = await BuildAsync(false);

        EventResponseOutcome outcome = await h.Handler.ReplayAsync(
            Redemption(),
            CancellationToken.None
        );

        TtsSpeakRequest request = Spoken(h).Should().ContainSingle().Subject;
        request.Text.Should().Be(Typed);
        request.RequestedByTwitchUserId.Should().Be(RewardRedeemedHandlerTests.ViewerTwitchId);
        outcome.TtsQueued.Should().Be(1);
        await held.Received(1)
            .IsTextHeldAsync(
                RewardRedeemedHandlerTests.Channel,
                RewardRedeemedHandlerTests.ViewerTwitchId,
                Typed,
                Arg.Any<CancellationToken>(),
                Arg.Any<DateTimeOffset?>()
            );
    }

    [Fact]
    public async Task A_live_redemption_with_a_held_text_is_not_spoken_either()
    {
        (RewardRedeemedHandlerTests.Harness h, _) = await BuildAsync(true);

        await h.Handler.HandleAsync(Redemption());

        Spoken(h).Should().BeEmpty();
    }

    [Fact]
    public async Task A_held_input_is_removed_from_the_generic_response()
    {
        (RewardRedeemedHandlerTests.Harness h, _) = await BuildAsync(true);

        await h.Handler.ReplayAsync(Redemption(), CancellationToken.None);

        await h
            .Executor.Received(1)
            .RunByHandAsync(
                RewardRedeemedHandlerTests.Channel,
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Is<Dictionary<string, string>>(variables =>
                    variables["input"] == string.Empty && variables["input.held"] == "true"
                ),
                EventResponseRun.Replay,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task An_approved_input_reaches_the_generic_response()
    {
        (RewardRedeemedHandlerTests.Harness h, _) = await BuildAsync(false);

        await h.Handler.ReplayAsync(Redemption(), CancellationToken.None);

        await h
            .Executor.Received(1)
            .RunByHandAsync(
                RewardRedeemedHandlerTests.Channel,
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Is<Dictionary<string, string>>(variables =>
                    variables["input"] == Typed && variables["input.held"] == "false"
                ),
                EventResponseRun.Replay,
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData(true, "")]
    [InlineData(false, Typed)]
    public async Task A_reward_bound_to_a_command_hands_it_only_released_viewer_input(
        bool held,
        string expected
    )
    {
        IHeldTextService heldText = Substitute.For<IHeldTextService>();
        heldText
            .IsTextHeldAsync(
                RewardRedeemedHandlerTests.Channel,
                RewardRedeemedHandlerTests.ViewerTwitchId,
                Typed,
                Arg.Any<CancellationToken>(),
                Arg.Any<DateTimeOffset?>()
            )
            .Returns(held);
        ICommandInvoker invoker = Substitute.For<ICommandInvoker>();
        invoker
            .InvokeAsync(
                Arg.Any<Guid>(),
                Arg.Any<BindingTarget>(),
                Arg.Any<InvocationContext>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new InvocationOutcome(true, "done", null)));
        RewardRedeemedHandlerTests.Harness h = RewardRedeemedHandlerTests.Build(
            configure: services => services.AddSingleton(heldText).AddSingleton(invoker)
        );
        Reward reward = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = RewardRedeemedHandlerTests.Channel,
            Title = "Text-to-Speech Message",
            TwitchRewardId = "tw-held-1",
        };
        reward.SetBindingTarget(new(BindingTargetKind.Command, Guid.CreateVersion7().ToString()));
        h.Db.Rewards.Add(reward);
        await h.Db.SaveChangesAsync();

        await h.Handler.HandleAsync(Redemption());

        await invoker
            .Received(1)
            .InvokeAsync(
                RewardRedeemedHandlerTests.Channel,
                Arg.Any<BindingTarget>(),
                Arg.Is<InvocationContext>(context =>
                    context.Args == expected
                    && context.Variables!["input"] == expected
                    && context.Variables["input.held"] == (held ? "true" : "false")
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData(true, "")]
    [InlineData(false, Typed)]
    public async Task Reward_pipeline_receives_only_released_viewer_input(
        bool held,
        string expected
    )
    {
        (RewardRedeemedHandlerTests.Harness h, _) = await BuildAsync(held);
        h.Db.Rewards.Single().PipelineJson = "{\"steps\":[]}";
        await h.Db.SaveChangesAsync();

        await h.Handler.HandleAsync(Redemption());

        await h
            .Engine.Received(1)
            .ExecuteAsync(
                Arg.Is<PipelineRequest>(request =>
                    request.InitialVariables["input"] == expected
                    && request.InitialVariables["input.held"] == (held ? "true" : "false")
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task A_reward_response_pipeline_carries_the_viewer_text_only_when_released(
        bool held,
        bool carriesText
    )
    {
        (RewardRedeemedHandlerTests.Harness h, _) = await BuildAsync(held);
        h.Db.Rewards.Single().Response = "thanks {input} {args}";
        await h.Db.SaveChangesAsync();

        await h.Handler.HandleAsync(Redemption());

        await h
            .Engine.Received(1)
            .ExecuteAsync(
                Arg.Is<PipelineRequest>(request =>
                    !request.RawMessage.Contains(Typed)
                    && !request.PipelineJson.Contains(Typed)
                    && request.InitialVariables.Values.Any(value => value.Contains(Typed))
                        == carriesText
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_held_text_reaches_no_command_variable_or_argument()
    {
        IHeldTextService heldText = Substitute.For<IHeldTextService>();
        heldText
            .IsTextHeldAsync(
                RewardRedeemedHandlerTests.Channel,
                RewardRedeemedHandlerTests.ViewerTwitchId,
                Typed,
                Arg.Any<CancellationToken>(),
                Arg.Any<DateTimeOffset?>()
            )
            .Returns(true);
        ICommandInvoker invoker = Substitute.For<ICommandInvoker>();
        invoker
            .InvokeAsync(
                Arg.Any<Guid>(),
                Arg.Any<BindingTarget>(),
                Arg.Any<InvocationContext>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new InvocationOutcome(true, "done", null)));
        RewardRedeemedHandlerTests.Harness h = RewardRedeemedHandlerTests.Build(
            configure: services => services.AddSingleton(heldText).AddSingleton(invoker)
        );
        Reward reward = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = RewardRedeemedHandlerTests.Channel,
            Title = "Text-to-Speech Message",
            TwitchRewardId = "tw-held-1",
        };
        reward.SetBindingTarget(new(BindingTargetKind.Command, Guid.CreateVersion7().ToString()));
        h.Db.Rewards.Add(reward);
        await h.Db.SaveChangesAsync();

        await h.Handler.HandleAsync(Redemption());

        await invoker
            .Received(1)
            .InvokeAsync(
                Arg.Any<Guid>(),
                Arg.Any<BindingTarget>(),
                Arg.Is<InvocationContext>(context =>
                    !context.Args.Contains(Typed)
                    && !context.Variables!.Values.Any(value => value.Contains(Typed))
                ),
                Arg.Any<CancellationToken>()
            );
    }
}
