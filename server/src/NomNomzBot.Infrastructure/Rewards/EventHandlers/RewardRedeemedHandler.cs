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

using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Abstractions.Transport;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Rewards.Dtos;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Rewards.Entities;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using NomNomzBot.Infrastructure.Tts.PipelineActions;

namespace NomNomzBot.Infrastructure.Rewards.EventHandlers;

/// <summary>
/// Handles channel point reward redemptions.
/// Looks up the Reward entity by its Twitch reward ID and executes the
/// configured PipelineJson. If the reward has a simple Response text,
/// that is used directly. With no reward-specific behavior, the generic
/// <c>channel.channel_points_custom_reward_redemption.add</c> event response
/// runs through the shared executor.
///
/// It is also the presentation half for a dashboard replay (<see cref="IEventResponsePresenter"/>): a replay runs
/// the same reward behavior again — the bound pipeline or target, the spoken input, the generic response — but
/// not the parts that belong to the one real redemption: the permission refund, the countdown timer, and the
/// after-processed event.
/// </summary>
public sealed class RewardRedeemedHandler
    : IEventHandler<RewardRedeemedEvent>,
        IEventResponsePresenter
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IPipelineEngine _pipeline;
    private readonly IEventBus _eventBus;
    private readonly ILogger<RewardRedeemedHandler> _logger;

    public RewardRedeemedHandler(
        IServiceScopeFactory scopeFactory,
        IPipelineEngine pipeline,
        IEventBus eventBus,
        ILogger<RewardRedeemedHandler> logger
    )
    {
        _scopeFactory = scopeFactory;
        _pipeline = pipeline;
        _eventBus = eventBus;
        _logger = logger;
    }

    public Type EventType => typeof(RewardRedeemedEvent);

    public async Task HandleAsync(
        RewardRedeemedEvent @event,
        CancellationToken cancellationToken = default
    ) => await RunAsync(@event, replay: false, cancellationToken);

    public async Task<EventResponseOutcome> ReplayAsync(
        IDomainEvent @event,
        CancellationToken ct
    ) =>
        @event is RewardRedeemedEvent redemption
            ? await RunAsync(redemption, replay: true, ct)
            : EventResponseOutcome.None;

    private async Task<EventResponseOutcome> RunAsync(
        RewardRedeemedEvent @event,
        bool replay,
        CancellationToken cancellationToken
    )
    {
        Guid broadcasterId = @event.BroadcasterId;
        if (broadcasterId == Guid.Empty)
            return EventResponseOutcome.None;

        using IServiceScope scope = _scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        // The viewer's text is spam-checked at the door, before anything speaks, shows or runs it (Stoney,
        // 2026-12-01). A replay never acts on an account: the redemption is long settled.
        if (
            !replay
            && !string.IsNullOrWhiteSpace(@event.UserInput)
            && await scope
                .ServiceProvider.GetRequiredService<IViewerTextSpamGate>()
                .BlocksAsync(
                    new ViewerTextEntry(
                        broadcasterId,
                        AuthEnums.Platform.Twitch,
                        @event.RedemptionId,
                        @event.UserId,
                        @event.UserLogin ?? @event.UserId,
                        @event.UserDisplayName,
                        @event.UserInput
                    ),
                    cancellationToken
                )
        )
        {
            _logger.LogWarning(
                "Redemption {RedemptionId} in {Channel} carried spam text — nothing of it ran",
                @event.RedemptionId,
                broadcasterId
            );
            return EventResponseOutcome.None;
        }

        // Look up Reward entity matched by TwitchRewardId
        Reward? reward = await db.Rewards.FirstOrDefaultAsync(
            r => r.BroadcasterId == broadcasterId && r.TwitchRewardId == @event.RewardId,
            cancellationToken
        );

        // A managed reward the broadcaster disabled locally runs none of its bot-side behavior — no
        // timer, no bound pipeline, no Response text, no generic event response — even though Twitch
        // itself already granted the redemption (Twitch's own pause/enable state is IsPaused, separate
        // from this local kill switch). An unmanaged/unrecognized reward (reward is null) is unaffected.
        if (reward is { IsEnabled: false })
        {
            _logger.LogDebug(
                "Reward {RewardId} in {Channel} is disabled — skipping redemption behavior",
                @event.RewardId,
                broadcasterId
            );
            return EventResponseOutcome.None;
        }

        // A viewer below the reward's permission is refunded and told so; nothing of the reward runs
        // (legacy parity: no timer, no pipeline, no generic response). A replay makes the same call but
        // never refunds: the redemption is long settled, and a refused one must stay refused.
        if (
            reward is not null
            && (
                replay
                    ? !await RewardPermissionGate.MeetsPermissionAsync(
                        scope.ServiceProvider,
                        db,
                        reward,
                        @event,
                        cancellationToken
                    )
                    : await RewardPermissionGate.TryRefuseAsync(
                        scope.ServiceProvider,
                        db,
                        reward,
                        @event,
                        _logger,
                        cancellationToken
                    )
            )
        )
            return EventResponseOutcome.None;

        // The viewer's own text, resolved once for every use below: the spoken line, the {input} variable and the
        // text a bound command receives. It stays as typed unless the channel and the viewer allow templates.
        IHeldTextService heldText = scope.ServiceProvider.GetRequiredService<IHeldTextService>();
        bool inputHeld =
            !string.IsNullOrWhiteSpace(@event.UserInput)
            && await heldText.IsTextHeldAsync(
                broadcasterId,
                @event.UserId,
                @event.UserInput,
                cancellationToken,
                replay ? @event.OccurredAt : null
            );
        @event = inputHeld
            ? WithInput(@event, null)
            : await WithResolvedInputAsync(scope, @event, reward, replay, cancellationToken);
        Dictionary<string, string> variables = BuildVariables(@event);
        variables["input.held"] = inputHeld ? "true" : "false";

        // A time-limited reward starts its countdown the moment it's redeemed (idempotent per
        // redemption — an EventSub redelivery returns the existing timer). Orthogonal to the response, and
        // not part of a replay: the one real redemption owns its timer.
        if (!replay && reward?.TimerDurationSeconds is { } timerSeconds and > 0)
        {
            IRedemptionTimerService timers =
                scope.ServiceProvider.GetRequiredService<IRedemptionTimerService>();
            Result<RedemptionTimerDto> started = await timers.StartAsync(
                broadcasterId,
                @event.RedemptionId,
                @event.RewardId,
                @event.RewardTitle,
                @event.UserDisplayName,
                timerSeconds,
                cancellationToken
            );
            if (started.IsFailure)
                _logger.LogWarning(
                    "Redemption timer failed to start for {RedemptionId} in {Channel}: {Error}",
                    @event.RedemptionId,
                    broadcasterId,
                    started.ErrorMessage
                );
        }

        // A reward that speaks reads the viewer's text aloud in their own voice. Orthogonal to the response.
        EventResponseOutcome outcome = EventResponseOutcome.None;
        RunVerdict? speechRefusal = null;
        if (
            reward is { SpeaksViaTts: true }
            && !inputHeld
            && !string.IsNullOrWhiteSpace(@event.UserInput)
        )
        {
            (bool spoken, speechRefusal) = await SpeakRedemptionTextAsync(
                scope,
                db,
                broadcasterId,
                @event,
                cancellationToken
            );
            outcome = new(0, spoken ? 1 : 0, 0);
        }

        // A reward bound straight to a command or an action runs it through the one invoker: no wrapper pipeline.
        // A pipeline target (or none) keeps the path below unchanged.
        if (
            reward?.GetBindingTarget() is
            { Kind: BindingTargetKind.Command or BindingTargetKind.Action } target
        )
        {
            (bool targetRan, EventResponseOutcome shown) = await RunDirectTargetAsync(
                scope,
                broadcasterId,
                target,
                @event,
                variables,
                replay,
                cancellationToken
            );
            await SettleRedemptionAsync(
                scope,
                db,
                reward,
                @event,
                replay,
                targetRan ? RunVerdict.Worked : RunVerdict.Failed,
                cancellationToken
            );
            return outcome.Plus(shown);
        }

        string? pipelineJson = reward?.PipelineJson;
        // Set only when pipelineJson below actually came from this bound pipeline's own graph — never for
        // the inline reward.PipelineJson or the synthetic BuildResponsePipeline fallback, neither of which
        // has real PipelineStep rows behind it. Required so the engine dispatches this reward's block-kind
        // steps (if/switch/loop/random_branch/try/detached_step) through its tree walker instead of its
        // flat-only JSON fallback.
        Guid? pipelineId = null;

        // A reward can bind a SAVED pipeline (the reward analogue of a timer's PipelineId): load its compiled
        // graph and run that — the path a reward-triggered play_sound takes. Takes precedence over the inline
        // PipelineJson / Response fallbacks. A binding whose graph is missing/deleted degrades to those.
        if (reward?.PipelineId is { } boundPipelineId)
        {
            List<Guid> channels = await ConfigOwner.OwnAndConfigAsync(
                db,
                broadcasterId,
                cancellationToken
            );
            string? graphJson = await db
                .Pipelines.IgnoreQueryFilters()
                .Where(p =>
                    p.Id == boundPipelineId
                    && channels.Contains(p.BroadcasterId)
                    && p.DeletedAt == null
                )
                .Select(p => p.GraphJsonCache)
                .FirstOrDefaultAsync(cancellationToken);
            if (!string.IsNullOrEmpty(graphJson))
            {
                pipelineJson = graphJson;
                pipelineId = boundPipelineId;
            }
            else
                _logger.LogWarning(
                    "Reward {RewardId} in {Channel} binds pipeline {PipelineId} with no executable graph — falling back",
                    @event.RewardId,
                    broadcasterId,
                    boundPipelineId
                );
        }

        // Fall back to simple Response text as a send_message pipeline
        if (pipelineJson is null && !string.IsNullOrWhiteSpace(reward?.Response))
        {
            pipelineJson = BuildResponsePipeline(reward.Response, reward.ReplyDelivery);
        }

        // No reward-specific behavior → the generic redemption event response (the row the
        // event-responses page edits), through the shared executor like every other trigger source.
        if (string.IsNullOrWhiteSpace(pipelineJson))
        {
            EventResponseOutcome generic = await RunGenericResponseAsync(
                scope,
                broadcasterId,
                @event,
                variables,
                replay,
                cancellationToken
            );
            // The executor reports no verdict for a live run: a set-up response counts as worked. A reward
            // with no response at all and nothing spoken had nothing to run.
            bool ranSomething =
                outcome.TtsQueued > 0
                || await HasGenericResponseAsync(db, broadcasterId, cancellationToken);
            await SettleRedemptionAsync(
                scope,
                db,
                reward,
                @event,
                replay,
                ranSomething ? RunVerdict.Worked : speechRefusal ?? RunVerdict.NothingToRun,
                cancellationToken
            );
            return outcome.Plus(generic);
        }

        _logger.LogDebug(
            "Executing pipeline for reward {RewardId} in channel {Channel}",
            @event.RewardId,
            broadcasterId
        );

        // A replay hands the run no activity-row id: the utterance a replayed play_tts queues must not be
        // captured under the original redemption a second time.
        PipelineExecutionResult? run = await ExecutePipelineAsync(
            broadcasterId,
            pipelineId,
            pipelineJson,
            @event,
            replay ? null : @event.EventId.ToString(),
            variables,
            replay,
            cancellationToken
        );
        await SettleRedemptionAsync(
            scope,
            db,
            reward,
            @event,
            replay,
            VerdictOf(run, @event.RedemptionId),
            cancellationToken
        );
        return run is null ? outcome : outcome.Plus(ReplaySteps.Tally(run));
    }

    /// <summary>How a redemption's run ended, as far as settling the redemption cares.</summary>
    private enum RunVerdict
    {
        Worked,
        Failed,

        /// <summary>The reward has no pipeline, command, action, reply or event response to run.</summary>
        NothingToRun,

        /// <summary>Speech was all the reward had, and the channel's characters are used up.</summary>
        SpeechAllowanceSpent,

        /// <summary>Speech was all the reward had, and the text-to-speech service refused it.</summary>
        SpeechRefused,

        /// <summary>The run settled the redemption itself, or is parked and settles it later.</summary>
        LeaveAlone,
    }

    private static RunVerdict VerdictOf(PipelineExecutionResult? run, string redemptionId)
    {
        if (run is null)
            return RunVerdict.Failed;
        if (run.Outcome is PipelineOutcome.Suspended)
            return RunVerdict.LeaveAlone;
        // A step can settle another viewer's redemption; this one still needs its own ending then.
        bool settledItself = run.StepLogs.Any(log =>
            log.Succeeded && log.SettledRedemptionId == redemptionId
        );
        if (settledItself)
            return RunVerdict.LeaveAlone;
        return run.Outcome is PipelineOutcome.Completed or PipelineOutcome.Stopped
            ? RunVerdict.Worked
            : RunVerdict.Failed;
    }

    /// <summary>
    /// Once the run ended: a worked run on auto accept marks the redemption FULFILLED. A redemption that could not
    /// run is refunded, answered in chat and raised to the streamer, with or without auto accept. Never on a replay
    /// (the redemption is long settled) and never for a run that settled it.
    /// </summary>
    private async Task SettleRedemptionAsync(
        IServiceScope scope,
        IApplicationDbContext db,
        Reward? reward,
        RewardRedeemedEvent @event,
        bool replay,
        RunVerdict verdict,
        CancellationToken ct
    )
    {
        if (replay || reward is null || verdict is RunVerdict.LeaveAlone)
            return;

        if (verdict is RunVerdict.Worked)
        {
            if (reward.AutoAccept)
                await FulfillAsync(scope, @event, ct);
            return;
        }

        // Another app's reward with nothing to run is that app's to handle, and the bot cannot refund it.
        if (verdict is RunVerdict.NothingToRun && !reward.IsManageable)
            return;

        await RefundNotRunAsync(scope, db, @event, verdict, ct);
    }

    private async Task RefundNotRunAsync(
        IServiceScope scope,
        IApplicationDbContext db,
        RewardRedeemedEvent @event,
        RunVerdict verdict,
        CancellationToken ct
    )
    {
        bool refunded = false;
        try
        {
            refunded = await RewardPermissionGate.RefundAndAnswerAsync(
                scope.ServiceProvider,
                db,
                @event,
                BuiltinResponseSlots.Reward.NotRun,
                _logger,
                ct
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Refund of redemption {RedemptionId} in {Channel} that could not run failed",
                @event.RedemptionId,
                @event.BroadcasterId
            );
        }

        await _eventBus.PublishAsync(
            new RedemptionNotRunEvent
            {
                BroadcasterId = @event.BroadcasterId,
                RewardTitle = @event.RewardTitle,
                RedemptionId = @event.RedemptionId,
                ViewerDisplayName = @event.UserDisplayName,
                Reason = verdict switch
                {
                    RunVerdict.NothingToRun => RedemptionNotRunEvent.NothingToRun,
                    RunVerdict.SpeechAllowanceSpent => RedemptionNotRunEvent.SpeechAllowanceSpent,
                    RunVerdict.SpeechRefused => RedemptionNotRunEvent.SpeechRefused,
                    _ => RedemptionNotRunEvent.RunFailed,
                },
                Refunded = refunded,
            },
            ct
        );
    }

    /// <summary>Whether the channel has a generic redemption event response that runs when a reward has none.</summary>
    private static async Task<bool> HasGenericResponseAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        Guid configId = await ConfigOwner.ResolveAsync(db, broadcasterId, ct);
        return await db.EventResponses.AnyAsync(
            row =>
                row.BroadcasterId == configId
                && row.EventType == RewardRedeemedSampleSource.ResponseKey
                && (row.FollowsPlatformDefault || row.IsEnabled),
            ct
        );
    }

    private async Task FulfillAsync(
        IServiceScope scope,
        RewardRedeemedEvent @event,
        CancellationToken ct
    )
    {
        const string status = "FULFILLED";
        try
        {
            IRewardService rewards = scope.ServiceProvider.GetRequiredService<IRewardService>();
            Result settled = await rewards.SetRedemptionStatusAsync(
                @event.BroadcasterId.ToString(),
                @event.RedemptionId,
                status,
                @event.RewardId,
                ct
            );
            if (settled.IsFailure)
                _logger.LogWarning(
                    "Auto accept could not mark redemption {RedemptionId} in {Channel} {Status}: {Error}",
                    @event.RedemptionId,
                    @event.BroadcasterId,
                    status,
                    settled.ErrorMessage
                );
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Auto accept failed to mark redemption {RedemptionId} in {Channel} {Status}",
                @event.RedemptionId,
                @event.BroadcasterId,
                status
            );
        }
    }

    /// <summary>
    /// The redemption with its input resolved by <see cref="IViewerInputTemplateService"/>; the same event when there is
    /// no input, no service, or the text stays as typed.
    /// </summary>
    private static async Task<RewardRedeemedEvent> WithResolvedInputAsync(
        IServiceScope scope,
        RewardRedeemedEvent @event,
        Reward? reward,
        bool replay,
        CancellationToken ct
    )
    {
        IViewerInputTemplateService? templates =
            scope.ServiceProvider.GetService<IViewerInputTemplateService>();
        if (templates is null || string.IsNullOrWhiteSpace(@event.UserInput))
            return @event;

        string resolved = await templates.ResolveRewardInputAsync(
            @event.BroadcasterId,
            new ViewerInputIdentity(
                AuthEnums.Platform.Twitch,
                @event.UserId,
                @event.UserLogin,
                @event.UserDisplayName
            ),
            @event.UserInput,
            reward is { SpeaksViaTts: true },
            audit: !replay,
            ct
        );
        return resolved == @event.UserInput ? @event : WithInput(@event, resolved);
    }

    private static RewardRedeemedEvent WithInput(RewardRedeemedEvent @event, string? input) =>
        new()
        {
            EventId = @event.EventId,
            OccurredAt = @event.OccurredAt,
            BroadcasterId = @event.BroadcasterId,
            IsChannelIngress = @event.IsChannelIngress,
            RewardId = @event.RewardId,
            RewardTitle = @event.RewardTitle,
            RedemptionId = @event.RedemptionId,
            UserId = @event.UserId,
            UserDisplayName = @event.UserDisplayName,
            UserLogin = @event.UserLogin,
            Cost = @event.Cost,
            UserInput = input,
        };

    private static async Task<EventResponseOutcome> RunGenericResponseAsync(
        IServiceScope scope,
        Guid broadcasterId,
        RewardRedeemedEvent @event,
        Dictionary<string, string> variables,
        bool replay,
        CancellationToken ct
    )
    {
        IEventResponseExecutor executor =
            scope.ServiceProvider.GetRequiredService<IEventResponseExecutor>();
        if (replay)
            return await executor.RunByHandAsync(
                broadcasterId,
                RewardRedeemedSampleSource.ResponseKey,
                @event.UserId,
                @event.UserDisplayName,
                variables,
                EventResponseRun.Replay,
                ct
            );

        await executor.ExecuteAsync(
            broadcasterId,
            RewardRedeemedSampleSource.ResponseKey,
            @event.UserId,
            @event.UserDisplayName,
            variables,
            ct
        );
        return EventResponseOutcome.None;
    }

    /// <summary>
    /// Reads the viewer's text aloud. A refusal comes back as the verdict that names its reason, so a redemption
    /// that ran nothing else is refunded with that reason.
    /// </summary>
    private async Task<(bool Spoken, RunVerdict? Refusal)> SpeakRedemptionTextAsync(
        IServiceScope scope,
        IApplicationDbContext db,
        Guid broadcasterId,
        RewardRedeemedEvent @event,
        CancellationToken cancellationToken
    )
    {
        ITtsDispatchService? tts = scope.ServiceProvider.GetService<ITtsDispatchService>();
        if (tts is null)
            return (false, null);

        if (
            await TtsReadingRules.SkipsBotAccountAsync(
                scope.ServiceProvider.GetService<ITtsConfigService>(),
                scope.ServiceProvider.GetService<ITwitchBotIdentity>(),
                broadcasterId,
                @event.UserId,
                cancellationToken
            )
        )
            return (false, null);

        Guid viewerUserId = await db
            .Users.Where(u => u.TwitchUserId == @event.UserId)
            .Select(u => u.Id)
            .FirstOrDefaultAsync(cancellationToken);

        // The redemption already paid for the line, and Twitch has its own cooldown: the chat gates (bits floor,
        // role floor, per-viewer cooldown) do not apply.
        Result<TtsDispatchOutcome> spoken = await tts.RequestSpeakAsync(
            new TtsSpeakRequest(
                BroadcasterId: broadcasterId,
                RequestedByUserId: viewerUserId,
                RequestedByTwitchUserId: @event.UserId,
                RequestedByDisplayName: @event.UserDisplayName,
                Text: @event.UserInput!,
                VoiceIdOverride: null,
                BitsAmount: 0,
                CommunityStanding: await ViewerTtsStanding.OfAsync(
                    db,
                    broadcasterId,
                    AuthEnums.Platform.Twitch,
                    @event.UserId,
                    cancellationToken
                ),
                SourceMessageId: null,
                StreamId: null,
                Speaker: TtsSpeaker.Viewer,
                SpokenNames: [@event.UserDisplayName],
                AlreadyPaid: true,
                Source: new TtsRequestSource(@event.RewardId, @event.RedemptionId)
            ),
            cancellationToken
        );
        if (spoken.IsSuccess)
            return (true, null);

        _logger.LogWarning(
            "Reward {RewardId} in {Channel} could not speak the redemption text: {Error}",
            @event.RewardId,
            broadcasterId,
            spoken.ErrorMessage
        );
        RunVerdict refusal = spoken.ErrorCode switch
        {
            "QUOTA_EXCEEDED" => RunVerdict.SpeechAllowanceSpent,
            _ => RunVerdict.SpeechRefused,
        };
        return (false, refusal);
    }

    /// <summary>Runs the bound command or action: whether it succeeded, and what viewers saw of it.</summary>
    private async Task<(bool Succeeded, EventResponseOutcome Shown)> RunDirectTargetAsync(
        IServiceScope scope,
        Guid broadcasterId,
        BindingTarget target,
        RewardRedeemedEvent @event,
        Dictionary<string, string> variables,
        bool replay,
        CancellationToken ct
    )
    {
        bool succeeded = false;
        EventResponseOutcome shown = EventResponseOutcome.None;
        long startedAt = Stopwatch.GetTimestamp();
        try
        {
            ICommandInvoker invoker = scope.ServiceProvider.GetRequiredService<ICommandInvoker>();
            Result<InvocationOutcome> run = await invoker.InvokeAsync(
                broadcasterId,
                target,
                new(
                    @event.UserId,
                    @event.UserDisplayName,
                    @event.UserInput ?? string.Empty,
                    "reward",
                    Variables: variables,
                    IsReplay: replay
                ),
                ct
            );
            succeeded = run is { IsSuccess: true, Value.Succeeded: true };
            shown = run is { IsSuccess: true, Value.Shown: { } seen } ? seen : shown;
            if (!succeeded)
                _logger.LogWarning(
                    "Reward {RewardId} in {Channel} could not run its {Kind} target: {Error}",
                    @event.RewardId,
                    broadcasterId,
                    target.Kind,
                    run.IsFailure ? run.ErrorMessage : run.Value.Error
                );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to run reward target in channel {Channel}", broadcasterId);
        }

        if (!replay)
            await PublishAfterProcessedAsync(
                broadcasterId,
                @event.RewardId,
                @event.RedemptionId,
                succeeded,
                Stopwatch.GetElapsedTime(startedAt),
                ct
            );

        return (succeeded, shown);
    }

    /// <summary>The variables a redemption hands its reward pipeline or event response.</summary>
    internal static Dictionary<string, string> BuildVariables(RewardRedeemedEvent @event)
    {
        Dictionary<string, string> variables = new(StringComparer.OrdinalIgnoreCase)
        {
            ["reward"] = @event.RewardTitle,
            ["reward.id"] = @event.RewardId,
            ["redemption.id"] = @event.RedemptionId,
            ["cost"] = @event.Cost.ToString(),
            ["input"] = @event.UserInput ?? string.Empty,
        };
        TemplateSubject.SeedUser(
            variables,
            @event.UserId,
            @event.UserLogin,
            @event.UserDisplayName
        );
        return variables;
    }

    /// <summary>
    /// The one-step <c>send_message</c> pipeline a reward's simple Response runs as. A reward that sets a
    /// <paramref name="delivery"/> hands it to the step as <c>reply_target</c> / <c>reply_html</c>, so the line
    /// goes where the reward says; a reward that sets none builds the same step it always did.
    /// </summary>
    internal static string BuildResponsePipeline(string message, ReplyDelivery? delivery)
    {
        string escaped = message.Replace("\\", "\\\\").Replace("\"", "\\\"");
        string deliveryParams = delivery is null
            ? string.Empty
            : $",\"reply_target\":\"{delivery.Target.ToString().ToLowerInvariant()}\",\"reply_html\":{(delivery.Html ? "true" : "false")}";
        return "{\"steps\":[{\"action\":{\"type\":\"send_message\",\"message\":\""
            + escaped
            + "\",\"target\":\"channel\""
            + deliveryParams
            + "}}]}";
    }

    /// <summary>Runs the reward's pipeline; null when the run threw. A live run reports the result on the bus,
    /// a replay does not.</summary>
    private async Task<PipelineExecutionResult?> ExecutePipelineAsync(
        Guid broadcasterId,
        Guid? pipelineId,
        string pipelineJson,
        RewardRedeemedEvent redemption,
        string? channelEventId,
        Dictionary<string, string> variables,
        bool replay,
        CancellationToken ct
    )
    {
        PipelineExecutionResult? result = null;
        bool succeeded = false;
        TimeSpan duration;
        long startedAt = Stopwatch.GetTimestamp();
        try
        {
            result = await _pipeline.ExecuteAsync(
                new()
                {
                    BroadcasterId = broadcasterId,
                    // Only set when pipelineJson came from a real bound Pipeline row (see the caller) — lets
                    // the engine dispatch block-kind steps (if/switch/loop/random_branch/try/detached_step)
                    // through its tree walker instead of its flat-only JSON fallback.
                    PipelineId = pipelineId,
                    PipelineJson = pipelineJson,
                    TriggeredByUserId = redemption.UserId,
                    TriggeredByPlatform = AuthEnums.Platform.Twitch,
                    TriggeredByDisplayName = redemption.UserDisplayName,
                    RedemptionId = redemption.RedemptionId,
                    RewardId = redemption.RewardId,
                    // The redemption's own activity-feed row id — a reward's pipeline can include play_tts,
                    // and that utterance's dispatched event needs this to correlate its Replay capture back
                    // to the redemption (S-REPLAY-TTS-PIPELINE-CORRELATION).
                    ChannelEventId = channelEventId,
                    RawMessage = string.Empty,
                    InitialVariables = variables,
                    IsReplay = replay,
                },
                ct
            );
            succeeded = result.Outcome is PipelineOutcome.Completed or PipelineOutcome.Stopped;
            duration = result.Duration;
        }
        catch (Exception ex)
        {
            duration = Stopwatch.GetElapsedTime(startedAt);
            _logger.LogError(
                ex,
                "Failed to execute reward pipeline in channel {Channel}",
                broadcasterId
            );
        }

        if (!replay)
            await PublishAfterProcessedAsync(
                broadcasterId,
                redemption.RewardId,
                redemption.RedemptionId,
                succeeded,
                duration,
                ct
            );

        return result;
    }

    private async Task PublishAfterProcessedAsync(
        Guid broadcasterId,
        string rewardId,
        string redemptionId,
        bool succeeded,
        TimeSpan duration,
        CancellationToken ct
    )
    {
        try
        {
            await _eventBus.PublishAsync(
                new AfterRewardProcessedEvent
                {
                    BroadcasterId = broadcasterId,
                    RewardId = rewardId,
                    RedemptionId = redemptionId,
                    Succeeded = succeeded,
                    Duration = duration,
                },
                ct
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to publish AfterRewardProcessedEvent for {RedemptionId} in channel {Channel}",
                redemptionId,
                broadcasterId
            );
        }
    }
}
