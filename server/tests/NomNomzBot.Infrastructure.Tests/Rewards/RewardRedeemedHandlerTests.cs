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
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Infrastructure.Rewards.EventHandlers;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Rewards;

/// <summary>
/// Proves the reward→pipeline binding (handoff qtkitte item): a reward carrying a <c>PipelineId</c> dispatches
/// that saved pipeline's compiled graph through <see cref="IPipelineEngine"/> on redemption (the path a
/// reward-triggered <c>play_sound</c> takes), while a reward with no bound pipeline / inline response falls
/// through to the generic redemption event response — unchanged behavior.
/// </summary>
public sealed partial class RewardRedeemedHandlerTests
{
    internal static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000c401");
    private static readonly Guid BoundPipelineId = Guid.Parse(
        "0192a000-0000-7000-8000-00000000c402"
    );

    internal sealed record Harness(
        RewardRedeemedHandler Handler,
        AuthDbContext Db,
        IPipelineEngine Engine,
        IEventResponseExecutor Executor,
        IRewardService Rewards,
        IChatProvider Chat,
        IBuiltinResponseComposer Composer,
        ITtsDispatchService Tts
    );

    internal const string ViewerTwitchId = "twitch-viewer-1";

    internal static readonly Guid ViewerUserId = Guid.Parse("0192a000-0000-7000-8000-00000000c403");

    /// <param name="viewerLevel">The unified-ladder level the role resolver reports for the redeeming viewer.</param>
    /// <param name="configure">Registers extra services (a test double) before the provider is built.</param>
    internal static Harness Build(int viewerLevel = 0, Action<IServiceCollection>? configure = null)
    {
        AuthDbContext db = AuthTestBuilder.NewContext();

        IPipelineEngine engine = Substitute.For<IPipelineEngine>();
        engine
            .ExecuteAsync(Arg.Any<PipelineRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                new PipelineExecutionResult
                {
                    ExecutionId = "x1",
                    Outcome = PipelineOutcome.Completed,
                    Duration = TimeSpan.Zero,
                }
            );
        IEventResponseExecutor executor = Substitute.For<IEventResponseExecutor>();
        IRedemptionTimerService timers = Substitute.For<IRedemptionTimerService>();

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
            .Returns(call => "composed:" + call.Arg<BuiltinResponseRequest>().Slot);
        ITtsDispatchService tts = Substitute.For<ITtsDispatchService>();
        tts.RequestSpeakAsync(Arg.Any<TtsSpeakRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new TtsDispatchOutcome(TtsDispatchDisposition.Dispatched, "v", "p", 1, 1, null)
                )
            );
        IRoleResolver roles = Substitute.For<IRoleResolver>();
        roles
            .ResolveEffectiveLevelAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(viewerLevel));

        db.Users.Add(
            new()
            {
                Id = ViewerUserId,
                TwitchUserId = ViewerTwitchId,
                Username = "viewer",
                UsernameNormalized = "viewer",
                DisplayName = "Viewer",
            }
        );
        db.SaveChanges();

        ServiceCollection services = new();
        services
            .AddSingleton<IApplicationDbContext>(db)
            .AddSingleton(executor)
            .AddSingleton(timers)
            .AddSingleton(rewards)
            .AddSingleton(chat)
            .AddSingleton(composer)
            .AddSingleton(roles)
            .AddSingleton(tts)
            .AddSingleton(Substitute.For<IHeldTextService>())
            .AddSingleton(Substitute.For<IViewerTextSpamGate>());
        configure?.Invoke(services);
        ServiceProvider provider = services.BuildServiceProvider();

        RewardRedeemedHandler handler = new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            engine,
            new RecordingEventBus(),
            NullLogger<RewardRedeemedHandler>.Instance
        );

        return new(handler, db, engine, executor, rewards, chat, composer, tts);
    }

    private static RewardRedeemedEvent Redemption(string twitchRewardId, string? input = null) =>
        new()
        {
            BroadcasterId = Channel,
            RewardId = twitchRewardId,
            RewardTitle = "Play a sound",
            RedemptionId = "redemption-1",
            UserId = ViewerTwitchId,
            UserDisplayName = "Viewer",
            Cost = 100,
            UserInput = input,
        };

    [Fact]
    public async Task A_reward_bound_to_a_pipeline_dispatches_that_pipelines_graph_on_redemption()
    {
        Harness h = Build();
        const string graph = """{"actions":[{"type":"play_sound","clip":"airhorn"}]}""";
        h.Db.Pipelines.Add(
            new()
            {
                Id = BoundPipelineId,
                BroadcasterId = Channel,
                Name = "airhorn",
                TriggerKind = "reward",
                GraphJsonCache = graph,
            }
        );
        h.Db.Rewards.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Channel,
                Title = "Play a sound",
                TwitchRewardId = "tw-reward-1",
                PipelineId = BoundPipelineId,
            }
        );
        await h.Db.SaveChangesAsync();

        await h.Handler.HandleAsync(Redemption("tw-reward-1"));

        // The consequence: the bound pipeline's compiled graph runs, attributed to the redeeming viewer —
        // not the inline-response / generic fallbacks.
        await h
            .Engine.Received(1)
            .ExecuteAsync(
                Arg.Is<PipelineRequest>(r =>
                    r.BroadcasterId == Channel
                    // PipelineId must travel alongside PipelineJson: without it PipelineEngine can never
                    // load this pipeline's live PipelineStep rows and falls back to its flat-only JSON
                    // path, silently dropping any block-kind step (if/switch/loop/random_branch/try/
                    // detached_step) a reward's bound pipeline carries.
                    && r.PipelineId == BoundPipelineId
                    && r.PipelineJson == graph
                    && r.RewardId == "tw-reward-1"
                    && r.RedemptionId == "redemption-1"
                    && r.TriggeredByUserId == "twitch-viewer-1"
                ),
                Arg.Any<CancellationToken>()
            );
        await h
            .Executor.DidNotReceiveWithAnyArgs()
            .ExecuteAsync(default, default!, default, default, default!);
    }

    [Fact]
    public async Task An_old_reply_only_reward_runs_its_reply_as_a_send_message_step_and_no_bound_pipeline()
    {
        Harness h = Build();
        h.Db.Rewards.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Channel,
                Title = "Hydrate",
                TwitchRewardId = "tw-reply-1",
                Response = "drink water",
            }
        );
        await h.Db.SaveChangesAsync();

        await h.Handler.HandleAsync(Redemption("tw-reply-1"));

        await h
            .Engine.Received(1)
            .ExecuteAsync(
                Arg.Is<PipelineRequest>(r =>
                    r.BroadcasterId == Channel
                    && r.PipelineId == null
                    && r.RewardId == "tw-reply-1"
                    && r.PipelineJson!.Contains("\"type\":\"send_message\"")
                    && r.PipelineJson.Contains("\"message\":\"drink water\"")
                ),
                Arg.Any<CancellationToken>()
            );
    }

    private static async Task<Harness> BuildWithRewardAsync(bool speaksViaTts)
    {
        Harness h = Build();
        h.Db.Rewards.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Channel,
                Title = "Say it",
                TwitchRewardId = "tw-tts-1",
                SpeaksViaTts = speaksViaTts,
            }
        );
        await h.Db.SaveChangesAsync();
        return h;
    }

    [Fact]
    public async Task A_speaks_via_tts_reward_speaks_the_redemption_text_in_the_viewers_voice_past_the_cooldown()
    {
        Harness h = await BuildWithRewardAsync(speaksViaTts: true);

        await h.Handler.HandleAsync(Redemption("tw-tts-1", "hello chat"));

        await h
            .Tts.Received(1)
            .RequestSpeakAsync(
                Arg.Is<TtsSpeakRequest>(r =>
                    r.BroadcasterId == Channel
                    && r.Text == "hello chat"
                    && r.Speaker == TtsSpeaker.Viewer
                    && r.AlreadyPaid
                    && r.Source == new TtsRequestSource("tw-tts-1", "redemption-1")
                    && r.RequestedByTwitchUserId == ViewerTwitchId
                    && r.RequestedByUserId == ViewerUserId
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_reward_without_the_flag_does_not_speak()
    {
        Harness h = await BuildWithRewardAsync(speaksViaTts: false);

        await h.Handler.HandleAsync(Redemption("tw-tts-1", "hello chat"));

        await h.Tts.DidNotReceiveWithAnyArgs().RequestSpeakAsync(default!);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_speaks_via_tts_reward_with_blank_input_does_not_speak(string? input)
    {
        Harness h = await BuildWithRewardAsync(speaksViaTts: true);

        await h.Handler.HandleAsync(Redemption("tw-tts-1", input));

        await h.Tts.DidNotReceiveWithAnyArgs().RequestSpeakAsync(default!);
    }

    [Fact]
    public async Task A_reward_with_no_bound_pipeline_falls_through_to_the_generic_redemption_response()
    {
        Harness h = Build();
        h.Db.Rewards.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Channel,
                Title = "Just points",
                TwitchRewardId = "tw-reward-2",
            }
        );
        await h.Db.SaveChangesAsync();

        await h.Handler.HandleAsync(Redemption("tw-reward-2"));

        // No PipelineId / PipelineJson / Response → the shared executor runs the generic redemption event
        // response, keyed on the redemption topic; the pipeline engine is never invoked.
        await h.Engine.DidNotReceiveWithAnyArgs().ExecuteAsync(default!);
        await h
            .Executor.Received(1)
            .ExecuteAsync(
                Channel,
                "channel.channel_points_custom_reward_redemption.add",
                "twitch-viewer-1",
                "Viewer",
                Arg.Any<Dictionary<string, string>>(),
                Arg.Any<CancellationToken>()
            );
    }

    /// <summary>
    /// A broadcaster disabling a reward locally (dashboard toggle) must stop ALL of its bot-side behavior —
    /// the bound pipeline, the timer, and the generic event-response fallback — even though Twitch already
    /// granted the redemption (Twitch's own pause state is the separate IsPaused mirror). This is the state
    /// round-trip: a toggle that persists but nothing downstream reads is a dead flag.
    /// </summary>
    [Fact]
    public async Task A_disabled_reward_runs_none_of_its_redemption_behavior()
    {
        Harness h = Build();
        const string graph = """{"actions":[{"type":"play_sound","clip":"airhorn"}]}""";
        h.Db.Pipelines.Add(
            new()
            {
                Id = BoundPipelineId,
                BroadcasterId = Channel,
                Name = "airhorn",
                TriggerKind = "reward",
                GraphJsonCache = graph,
            }
        );
        h.Db.Rewards.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Channel,
                Title = "Play a sound",
                TwitchRewardId = "tw-reward-3",
                PipelineId = BoundPipelineId,
                IsEnabled = false,
            }
        );
        await h.Db.SaveChangesAsync();

        await h.Handler.HandleAsync(Redemption("tw-reward-3"));

        await h.Engine.DidNotReceiveWithAnyArgs().ExecuteAsync(default!);
        await h
            .Executor.DidNotReceiveWithAnyArgs()
            .ExecuteAsync(default, default!, default, default, default!);
    }

    private static async Task AddPipelineRewardAsync(Harness h, string permission)
    {
        h.Db.Pipelines.Add(
            new()
            {
                Id = BoundPipelineId,
                BroadcasterId = Channel,
                Name = "airhorn",
                TriggerKind = "reward",
                GraphJsonCache = """{"actions":[{"type":"play_sound","clip":"airhorn"}]}""",
            }
        );
        h.Db.Rewards.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = Channel,
                Title = "Mods only sound",
                TwitchRewardId = "tw-reward-4",
                PipelineId = BoundPipelineId,
                Permission = permission,
            }
        );
        await h.Db.SaveChangesAsync();
    }

    /// <summary>
    /// A reward's Permission floor was stored but never enforced: a plain viewer could redeem a moderator-only
    /// reward and run its pipeline. Legacy refused the redemption: points back (CANCELED) and a chat line.
    /// </summary>
    [Fact]
    public async Task A_redemption_by_a_viewer_below_the_reward_permission_is_refunded_and_runs_no_pipeline()
    {
        Harness h = Build(viewerLevel: PermissionLevel.Subscriber.ToLevelValue());
        await AddPipelineRewardAsync(h, "moderator");

        await h.Handler.HandleAsync(Redemption("tw-reward-4"));

        await h
            .Rewards.Received(1)
            .SetRedemptionStatusAsync(
                Channel.ToString(),
                "redemption-1",
                "CANCELED",
                "tw-reward-4",
                Arg.Any<CancellationToken>()
            );
        await h
            .Composer.Received(1)
            .ComposeAsync(
                Arg.Is<BuiltinResponseRequest>(r =>
                    r.BroadcasterId == Channel
                    && r.BuiltinKey == BuiltinResponseSlots.Reward.Key
                    && r.Slot == BuiltinResponseSlots.Reward.NoPermission
                    && r.Variables != null
                    && r.Variables["user"] == "Viewer"
                ),
                Arg.Any<CancellationToken>()
            );
        await h
            .Chat.Received(1)
            .SendMessageAsync(Channel, "composed:nopermission", Arg.Any<CancellationToken>());
        await h.Engine.DidNotReceiveWithAnyArgs().ExecuteAsync(default!);
        await h
            .Executor.DidNotReceiveWithAnyArgs()
            .ExecuteAsync(default, default!, default, default, default!);
    }

    [Theory]
    [InlineData("moderator", 10)]
    [InlineData("moderator", 40)]
    [InlineData("everyone", 0)]
    public async Task A_redemption_by_a_viewer_at_or_above_the_reward_permission_runs_the_pipeline_as_before(
        string permission,
        int viewerLevel
    )
    {
        Harness h = Build(viewerLevel);
        await AddPipelineRewardAsync(h, permission);

        await h.Handler.HandleAsync(Redemption("tw-reward-4"));

        await h
            .Engine.Received(1)
            .ExecuteAsync(
                Arg.Is<PipelineRequest>(r =>
                    r.PipelineId == BoundPipelineId && r.RedemptionId == "redemption-1"
                ),
                Arg.Any<CancellationToken>()
            );
        await h
            .Rewards.DidNotReceiveWithAnyArgs()
            .SetRedemptionStatusAsync(default!, default!, default!);
        await h.Chat.DidNotReceiveWithAnyArgs().SendMessageAsync(default, default!);
    }
}
