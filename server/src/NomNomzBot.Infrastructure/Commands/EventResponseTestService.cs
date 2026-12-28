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

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Abstractions.Transport;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Commands.TestFire;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Platform.Eventing;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>
/// <see cref="IEventResponseTestService"/>: builds the sample event, then runs it through the REAL
/// <see cref="EventResponseExecutor"/> as a test (<see cref="EventResponseRun.Test"/>): every step runs, as for
/// the real event. The executor's chat, overlay and pipeline seams are wrapped by recorders so the result can
/// say what was presented. A preview runs the same way with outlets that send nothing and start nothing. This
/// type itself publishes no event and writes no activity or journal row.
/// </summary>
public sealed class EventResponseTestService : IEventResponseTestService
{
    private readonly IApplicationDbContext _db;
    private readonly IPipelineEngine _pipeline;
    private readonly ITemplateResolver _templates;
    private readonly IReplyDispatcher _replies;
    private readonly IOutboundSanctionAccessor _sanctions;
    private readonly IEventResponseOverlayNotifier _overlayNotifier;
    private readonly ITtsDispatchService _tts;
    private readonly ICommandInvoker _invoker;
    private readonly IOverlayPresenceRegistry _presence;
    private readonly ILogger<EventResponseExecutor> _logger;
    private readonly IHeldTextService? _heldText;
    private readonly ITtsConfigService? _ttsConfig;
    private readonly ITwitchBotIdentity? _botIdentity;
    private readonly ICurrentTenantService? _tenant;

    public EventResponseTestService(
        IApplicationDbContext db,
        IPipelineEngine pipeline,
        ITemplateResolver templates,
        IReplyDispatcher replies,
        IOutboundSanctionAccessor sanctions,
        IEventResponseOverlayNotifier overlayNotifier,
        ITtsDispatchService tts,
        ICommandInvoker invoker,
        IOverlayPresenceRegistry presence,
        ILogger<EventResponseExecutor> logger,
        IHeldTextService? heldText = null,
        ITtsConfigService? ttsConfig = null,
        ITwitchBotIdentity? botIdentity = null,
        ICurrentTenantService? tenant = null
    )
    {
        _tenant = tenant;
        _heldText = heldText;
        _ttsConfig = ttsConfig;
        _botIdentity = botIdentity;
        _db = db;
        _pipeline = pipeline;
        _templates = templates;
        _replies = replies;
        _sanctions = sanctions;
        _overlayNotifier = overlayNotifier;
        _tts = tts;
        _invoker = invoker;
        _presence = presence;
        _logger = logger;
    }

    public Task<Result<EventResponseTestResult>> FireAsync(
        Guid broadcasterId,
        string eventType,
        Guid callerUserId,
        CancellationToken ct = default
    ) => TestAsync(broadcasterId, eventType, callerUserId, live: true, ct);

    public Task<Result<EventResponseTestResult>> PreviewAsync(
        Guid broadcasterId,
        string eventType,
        Guid callerUserId,
        CancellationToken ct = default
    ) => TestAsync(broadcasterId, eventType, callerUserId, live: false, ct);

    private async Task<Result<EventResponseTestResult>> TestAsync(
        Guid broadcasterId,
        string eventType,
        Guid callerUserId,
        bool live,
        CancellationToken ct
    )
    {
        User? caller = await _db
            .Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == callerUserId, ct);
        if (caller is null)
            return Result.Failure<EventResponseTestResult>(
                "The caller was not found.",
                "NOT_FOUND"
            );

        EventResponseTestActor actor = new(
            caller.TwitchUserId ?? caller.Id.ToString(),
            caller.Username,
            caller.DisplayName
        );
        Dictionary<string, string>? sample = EventResponseTestSamples.For(eventType, actor);
        if (sample is null)
            return Result.Failure<EventResponseTestResult>(
                $"'{eventType}' is not an event type with a response.",
                "NOT_FOUND"
            );
        UseRealAlsoSaidClause(sample);

        return await LinkedChannelRun.RunAsync(
            _tenant,
            _db,
            broadcasterId,
            () => RunConfiguredAsync(broadcasterId, eventType, actor, sample, live, ct),
            ct
        );
    }

    /// <summary>Runs the response the real event would run: the main channel's, with the main channel's overlays.</summary>
    private async Task<Result<EventResponseTestResult>> RunConfiguredAsync(
        Guid broadcasterId,
        string eventType,
        EventResponseTestActor actor,
        Dictionary<string, string> sample,
        bool live,
        CancellationToken ct
    )
    {
        Guid configId = await ConfigOwner.ResolveAsync(_db, broadcasterId, ct);
        List<string> warnings = [];
        if (!_presence.IsOverlayConnected(configId))
            warnings.Add(EventResponseTestWarnings.NoOverlaySource);

        EventResponse? row = await _db.EventResponses.FirstOrDefaultAsync(
            r => r.BroadcasterId == configId && r.EventType == eventType,
            ct
        );
        if (!await IsEnabledAsync(row, ct))
        {
            warnings.Add(EventResponseTestWarnings.ResponseDisabled);
            return Result.Success(NothingPresented(eventType, sample, warnings));
        }

        if (await LacksPipelineAsync(row!, ct))
        {
            warnings.Add(EventResponseTestWarnings.NoPipeline);
            return Result.Success(NothingPresented(eventType, sample, warnings));
        }

        return Result.Success(
            await RunAsync(broadcasterId, eventType, actor, sample, warnings, live, ct)
        );
    }

    private async Task<EventResponseTestResult> RunAsync(
        Guid broadcasterId,
        string eventType,
        EventResponseTestActor actor,
        Dictionary<string, string> sample,
        List<string> warnings,
        bool live,
        CancellationToken ct
    )
    {
        // A preview resolves the response like a real run, with every outlet swapped for one that sends nothing.
        RecordingPipelineEngine engine = new(live ? _pipeline : new PreviewPipelineEngine());
        RecordingReplyDispatcher replies = new(live ? _replies : new PreviewReplyDispatcher());
        RecordingOverlayNotifier overlay = new(
            live ? _overlayNotifier : new PreviewOverlayNotifier()
        );
        RecordingTtsDispatch tts = new(_tts);
        EventResponseExecutor executor = new(
            _db,
            engine,
            _templates,
            replies,
            _sanctions,
            overlay,
            tts,
            live ? _invoker : new PreviewCommandInvoker(),
            _logger,
            _heldText,
            _ttsConfig,
            _botIdentity
        );

        EventResponseOutcome outcome = await executor.RunByHandAsync(
            broadcasterId,
            eventType,
            actor.UserId,
            actor.DisplayName,
            sample,
            EventResponseRun.Test,
            ct
        );

        List<StepExecutionLog> steps = [.. engine.Steps];
        if (outcome.BoundRun is EventResponseBoundRun bound)
            steps.Add(BoundStep(steps.Count, bound));

        EventResponseTestResult result = Presented(
            eventType,
            sample,
            replies.DeliveredLines.FirstOrDefault(),
            overlay.Alerts,
            steps,
            outcome,
            warnings,
            [.. tts.Lines, .. PlayTtsStepLines(engine.Steps)]
        );
        // A preview shows what would go out and counts nothing as gone out.
        return live switch
        {
            true => result,
            false => result with
            {
                TtsText = null,
                ChatMessagesSent = 0,
                TtsQueued = 0,
                OverlaysShown = 0,
                SpeechLines = [],
            },
        };
    }

    private static StepExecutionLog BoundStep(int index, EventResponseBoundRun bound) =>
        new()
        {
            StepIndex = index,
            ActionType = bound.Ran,
            Succeeded = bound.Succeeded,
            ErrorMessage = bound.Error,
            Duration = TimeSpan.Zero,
        };

    /// <summary>
    /// A play_tts step calls the speech service itself, out of reach of the recorder, so its step log is the record:
    /// the text is not known, and a failed step carries the refusal.
    /// </summary>
    private static IEnumerable<EventResponseTestSpeechLine> PlayTtsStepLines(
        IReadOnlyList<StepExecutionLog> steps
    ) =>
        steps
            .Where(s => s.ActionType == "play_tts")
            .Select(s => new EventResponseTestSpeechLine(
                null,
                s.Succeeded ? null : s.ErrorMessage ?? "The speech step failed."
            ));

    /// <summary>A real event carries <c>{also_said}</c> as the ready-made clause, not the bare message the sample table holds.</summary>
    private static void UseRealAlsoSaidClause(Dictionary<string, string> sample)
    {
        if (!sample.ContainsKey("also_said"))
            return;

        sample.TryGetValue("message", out string? message);
        sample["also_said"] = AlsoSaidClause.From(message);
    }

    /// <summary>The result of a fire that presented nothing: only the sample and the warnings.</summary>
    private static EventResponseTestResult NothingPresented(
        string eventType,
        Dictionary<string, string> sample,
        List<string> warnings
    ) => new(eventType, sample, null, null, [], [], 0, 0, 0, warnings, []);

    private static EventResponseTestResult Presented(
        string eventType,
        Dictionary<string, string> sample,
        string? chatLine,
        IReadOnlyList<string> alerts,
        IReadOnlyList<StepExecutionLog> steps,
        EventResponseOutcome outcome,
        List<string> warnings,
        IReadOnlyList<EventResponseTestSpeechLine> speechLines
    ) =>
        new(
            eventType,
            sample,
            chatLine,
            outcome.TtsQueued > 0 ? chatLine : null,
            alerts,
            [
                .. steps.Select(s => new EventResponseTestStep(
                    s.StepIndex,
                    s.ActionType,
                    s.Succeeded,
                    s.ErrorMessage,
                    s.Output
                )),
            ],
            outcome.ChatMessagesSent,
            outcome.TtsQueued,
            outcome.OverlaysShown,
            warnings,
            speechLines
        );

    /// <summary>A channel's own row is enabled by its flag; a row that follows the platform default is as enabled as that default.</summary>
    private async Task<bool> IsEnabledAsync(EventResponse? row, CancellationToken ct)
    {
        if (row is null)
            return false;
        if (!row.FollowsPlatformDefault)
            return row.IsEnabled;

        PlatformEventResponseDefault? platform =
            await _db.PlatformEventResponseDefaults.FirstOrDefaultAsync(
                d => d.EventType == row.EventType,
                ct
            );
        return platform is { IsEnabled: true };
    }

    /// <summary>True when a pipeline response has nothing to run: no bound pipeline, or one that is missing or disabled.</summary>
    private async Task<bool> LacksPipelineAsync(EventResponse row, CancellationToken ct)
    {
        if (row.FollowsPlatformDefault || row.ResponseType != "pipeline")
            return false;
        if (row.GetBindingTarget() is { Kind: not BindingTargetKind.Pipeline })
            return false;
        if (row.PipelineId is not Guid pipelineId)
            return true;

        return !await _db.Pipelines.AnyAsync(p => p.Id == pipelineId && p.IsEnabled, ct);
    }
}
