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

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Rewards.Entities;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Infrastructure.Rewards.EventHandlers;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Rewards;

/// <summary>
/// A redemption the bot cannot run (the reward has nothing to run, or its run failed) is refunded on Twitch,
/// answered in chat and raised to the streamer, also when the reward is not on auto accept.
/// </summary>
public sealed class RewardRedeemedHandlerNotRunTests
{
    private static readonly Guid Tenant = Guid.Parse("019f5c00-5555-7000-8000-000000000002");
    private const string ReplyLine = "@Alice, that reward could not run. Your points are back.";

    private sealed record Harness(
        IRewardService Rewards,
        IChatProvider Chat,
        IBuiltinResponseComposer Composer,
        RecordingEventBus Bus
    );

    private static RewardRedeemedEvent Redemption(string? input = null) =>
        new()
        {
            UserInput = input,
            BroadcasterId = Tenant,
            RewardId = "twitch-reward-2",
            RewardTitle = "Hydrate",
            RedemptionId = "redemption-11",
            UserId = "viewer-1",
            UserDisplayName = "Alice",
            Cost = 100,
        };

    private static async Task<Harness> RunAsync(
        Reward reward,
        Action<IPipelineEngine> arrange,
        ITtsDispatchService? tts = null
    )
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Rewards.Add(reward);
        await db.SaveChangesAsync();

        IRewardService rewards = Substitute.For<IRewardService>();
        rewards
            .SetRedemptionStatusAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true);
        IBuiltinResponseComposer composer = Substitute.For<IBuiltinResponseComposer>();
        composer
            .ComposeAsync(Arg.Any<BuiltinResponseRequest>(), Arg.Any<CancellationToken>())
            .Returns(ReplyLine);

        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(db);
        services.AddSingleton(rewards);
        services.AddSingleton(chat);
        services.AddSingleton(composer);
        services.AddSingleton(Substitute.For<IEventResponseExecutor>());
        services.AddSingleton(Substitute.For<IHeldTextService>());
        services.AddSingleton(Substitute.For<IViewerTextSpamGate>());
        if (tts is not null)
            services.AddSingleton(tts);
        IPipelineEngine engine = Substitute.For<IPipelineEngine>();
        arrange(engine);
        RecordingEventBus bus = new();
        RewardRedeemedHandler handler = new(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            engine,
            bus,
            NullLogger<RewardRedeemedHandler>.Instance
        );

        await handler.HandleAsync(Redemption(tts is null ? null : "hello chat"));
        return new Harness(rewards, chat, composer, bus);
    }

    private static Reward RewardWith(string? response) =>
        new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = Tenant,
            TwitchRewardId = "twitch-reward-2",
            Title = "Hydrate",
            Response = response,
            AutoAccept = false,
            IsManageable = true,
        };

    private static void EngineFails(IPipelineEngine engine) =>
        engine
            .ExecuteAsync(Arg.Any<PipelineRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                new PipelineExecutionResult
                {
                    ExecutionId = "run-1",
                    Outcome = PipelineOutcome.Failed,
                    Duration = TimeSpan.FromSeconds(1),
                    StepLogs = [],
                }
            );

    private static async Task AssertRefundedAnsweredAndRaisedAsync(Harness harness, string reason)
    {
        await harness
            .Rewards.Received(1)
            .SetRedemptionStatusAsync(
                Tenant.ToString(),
                "redemption-11",
                "CANCELED",
                "twitch-reward-2",
                Arg.Any<CancellationToken>()
            );
        await harness
            .Composer.Received(1)
            .ComposeAsync(
                Arg.Is<BuiltinResponseRequest>(request =>
                    request.BuiltinKey == "reward"
                    && request.Slot == "notrun"
                    && request.Variables != null
                    && request.Variables["user"] == "Alice"
                ),
                Arg.Any<CancellationToken>()
            );
        await harness
            .Chat.Received(1)
            .SendMessageAsync(Tenant, ReplyLine, Arg.Any<CancellationToken>());

        IDomainEvent notice = Assert.Single(
            harness.Bus.Published,
            published => published is RedemptionNotRunEvent
        );
        RedemptionNotRunEvent notRun = (RedemptionNotRunEvent)notice;
        Assert.Equal(Tenant, notRun.BroadcasterId);
        Assert.Equal("Hydrate", notRun.RewardTitle);
        Assert.Equal("redemption-11", notRun.RedemptionId);
        Assert.Equal("Alice", notRun.ViewerDisplayName);
        Assert.Equal(reason, notRun.Reason);
        Assert.True(notRun.Refunded);
    }

    [Fact]
    public async Task A_reward_with_nothing_to_run_is_refunded_answered_and_raised()
    {
        Harness harness = await RunAsync(RewardWith(response: null), _ => { });

        await AssertRefundedAnsweredAndRaisedAsync(harness, RedemptionNotRunEvent.NothingToRun);
    }

    [Fact]
    public async Task Another_apps_reward_with_nothing_to_run_stays_quiet()
    {
        Reward reward = RewardWith(response: null);
        reward.IsManageable = false;

        Harness harness = await RunAsync(reward, _ => { });

        await harness
            .Rewards.DidNotReceiveWithAnyArgs()
            .SetRedemptionStatusAsync(default!, default!, default!);
        await harness.Chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!);
        Assert.DoesNotContain(
            harness.Bus.Published,
            published => published is RedemptionNotRunEvent
        );
    }

    [Fact]
    public async Task A_speech_only_reward_over_the_allowance_is_refunded_and_names_the_allowance()
    {
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        tts.RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Failure<TtsDispatchOutcome>(
                    "This channel has used its TTS characters for this month.",
                    "QUOTA_EXCEEDED"
                )
            );
        Reward reward = RewardWith(response: null);
        reward.SpeaksViaTts = true;

        Harness harness = await RunAsync(reward, _ => { }, tts);

        await AssertRefundedAnsweredAndRaisedAsync(
            harness,
            RedemptionNotRunEvent.SpeechAllowanceSpent
        );
    }

    [Fact]
    public async Task A_failed_run_without_auto_accept_is_refunded_answered_and_raised()
    {
        Harness harness = await RunAsync(RewardWith("drink water"), EngineFails);

        await AssertRefundedAnsweredAndRaisedAsync(harness, RedemptionNotRunEvent.RunFailed);
    }

    [Fact]
    public async Task A_run_that_worked_is_left_in_the_queue_and_raises_nothing()
    {
        Harness harness = await RunAsync(
            RewardWith("drink water"),
            engine =>
                engine
                    .ExecuteAsync(Arg.Any<PipelineRequest>(), Arg.Any<CancellationToken>())
                    .Returns(
                        new PipelineExecutionResult
                        {
                            ExecutionId = "run-1",
                            Outcome = PipelineOutcome.Completed,
                            Duration = TimeSpan.FromSeconds(1),
                            StepLogs = [],
                        }
                    )
        );

        await harness
            .Rewards.DidNotReceiveWithAnyArgs()
            .SetRedemptionStatusAsync(default!, default!, default!);
        await harness.Chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!);
        Assert.DoesNotContain(
            harness.Bus.Published,
            published => published is RedemptionNotRunEvent
        );
    }
}
