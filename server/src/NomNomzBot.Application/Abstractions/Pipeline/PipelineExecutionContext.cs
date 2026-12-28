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

using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Domain.Chat.ValueObjects;

namespace NomNomzBot.Application.Abstractions.Pipeline;

// ─── Execution context ────────────────────────────────────────────────────────

/// <summary>
/// Mutable per-execution context. Never shared between executions.
/// </summary>
public sealed class PipelineExecutionContext
{
    public string ExecutionId { get; } = Guid.NewGuid().ToString("N")[..12];

    /// <summary>The tenant (channel) Guid this execution belongs to (schema §1.1, internal key).</summary>
    public required Guid BroadcasterId { get; init; }
    public required string TriggeredByUserId { get; init; }
    public Guid? ActorUserId { get; init; }

    /// <summary>The provider key (<c>AuthEnums.Platform</c>) the <see cref="TriggeredByUserId"/> belongs to, when it is a
    /// platform user id (a chat trigger). <c>null</c> means the id is internal or there is no actor.</summary>
    public string? TriggeredByPlatform { get; init; }
    public required string TriggeredByDisplayName { get; init; }

    /// <summary>How chat text names the trigger: the login (<c>user.name</c>) when the display name is not the login apart from case, so Twitch links the mention.</summary>
    public string TriggeredByChatName =>
        ChatMentionName.For(TriggeredByDisplayName, Variables.GetValueOrDefault("user.name"));
    public required string MessageId { get; init; }
    public string? RedemptionId { get; init; }
    public string? RewardId { get; init; }

    /// <summary>The activity-feed row id (a <c>DomainEventBase.EventId</c>) of the channel event that
    /// triggered this run, when the trigger was one — e.g. a reward redemption. Threaded down to
    /// <c>play_tts</c> so its dispatched utterance can correlate a Replay capture back to that event.
    /// <c>null</c> for chat-command/timer triggers, which log no ChannelEvent.</summary>
    public string? ChannelEventId { get; init; }

    /// <summary>What started this run: the redemption, else the chat message, else the channel event, else the run
    /// itself. The same when the trigger arrives twice; set by hand only to keep it across a pause.</summary>
    public string TriggerId
    {
        get => field ?? OwnTriggerId;
        init;
    }

    private string OwnTriggerId
    {
        get
        {
            string?[] ids = [RedemptionId, MessageId, ChannelEventId];
            return ids.FirstOrDefault(id => !string.IsNullOrEmpty(id)) ?? ExecutionId;
        }
    }

    public required string RawMessage { get; init; }
    public CancellationToken CancellationToken { get; init; }

    /// <summary>Pipeline-scoped variables. Keys without braces.</summary>
    public Dictionary<string, string> Variables { get; } = new(StringComparer.OrdinalIgnoreCase);

    public int CurrentStepIndex { get; set; }

    /// <summary>The saved step that runs now, the same id on every run of the pipeline. Null for a step that is
    /// not a saved row: an inline graph, or a step a script or widget runs.</summary>
    public Guid? CurrentStepId { get; set; }
    public bool ShouldStop { get; set; }

    /// <summary>Set by an action after it sent a chat message; copied into
    /// <see cref="PipelineExecutionResult.RepliedToChat"/> so a failed run is not answered twice.</summary>
    public bool RepliedToChat { get; set; }

    /// <summary>Set by an action that fails for a reason the person can act on. A failed chat run that sent
    /// nothing answers with this instead of the generic failure notice.</summary>
    public string? FailureReply { get; set; }

    /// <summary>Null keeps standalone pipeline behavior; false skips explicit speech; true speaks chat replies.</summary>
    public bool? SpeakWithTts { get; init; }

    /// <summary>The kind (<see cref="BotReplyKinds"/>) the chat replies of this run are tagged with.</summary>
    public string ReplyKind { get; init; } = BotReplyKinds.NeedToKnow;

    /// <summary>True when the owning pipeline has no explicit play_tts step.</summary>
    public bool AutoSpeakChatReplies { get; init; }

    /// <summary>True for a dashboard replay (<see cref="PipelineRequest.IsReplay"/>).</summary>
    public bool IsReplay { get; init; }

    /// <summary>Set by the <c>break</c> action; consumed by the innermost enclosing <c>loop</c> block.
    /// Outside a loop (<see cref="LoopDepth"/> == 0) it is an honest no-op — the engine never sets it
    /// (pipeline-control-flow.md D3).</summary>
    public bool ShouldBreakLoop { get; set; }

    /// <summary>Set by the <c>continue</c> action; consumed by the innermost enclosing <c>loop</c> block.
    /// Outside a loop it is an honest no-op, same as <see cref="ShouldBreakLoop"/>.</summary>
    public bool ShouldContinueLoop { get; set; }

    /// <summary>Nesting depth of <c>loop</c> blocks currently being walked; 0 means "not inside a loop".
    /// Used to decide whether a <c>break</c>/<c>continue</c> action has anywhere to act on.</summary>
    public int LoopDepth { get; set; }

    /// <summary>Number of <c>run_pipeline inline</c> frames currently open on THIS execution — spans
    /// pipeline boundaries (A calls B calls A increments the same counter), because an inline call
    /// shares this very context rather than creating a fresh one. Checked against
    /// <c>PipelineEngine.MaxRecursionDepth</c> before each new inline call; a chain that would exceed
    /// it is rejected before the callee's tree is even loaded (pipeline-control-flow.md D4).</summary>
    public int CallDepth { get; set; }

    /// <summary>Set by the <c>return_value</c> action; read by the caller's <c>run_pipeline inline</c>
    /// step immediately after the callee's tree walk finishes, then handed to the caller as
    /// <c>{{call.result}}</c> (pipeline-tree-and-editor.md §2.5). Cleared before each inline call so a
    /// callee that never returns leaves the caller with <c>null</c>, not a stale value from an earlier
    /// sibling call.</summary>
    public string? ReturnValue { get; set; }

    /// <summary>The step-by-step trace of a TEST run; null on every normal run, so tracing costs nothing there.</summary>
    public PipelineTraceCollector? Trace { get; init; }

    /// <summary>Per-step execution logs accumulated during the run.</summary>
    public List<StepExecutionLog> StepLogs { get; } = [];
}
