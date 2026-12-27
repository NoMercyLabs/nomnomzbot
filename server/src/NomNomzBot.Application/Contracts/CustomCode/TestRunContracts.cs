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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DevPlatform.Dtos;

namespace NomNomzBot.Application.Contracts.CustomCode;

/// <summary>
/// The inputs to a script dry-run (test-run): the seed variables and positional args the author supplies to
/// exercise the script's current version without causing real side effects. <see cref="Trigger"/> (a
/// <see cref="TriggerSample.Id"/>) seeds the triggering user and the variables a live event sets; the request's own
/// <see cref="Variables"/> win over the sample's. <see cref="Role"/> is the viewer role written to <c>user.role</c>.
/// </summary>
public sealed record ScriptTestRunRequest(
    IReadOnlyDictionary<string, string> Variables,
    IReadOnlyList<string> Args,
    string? Trigger = null,
    string? Role = null,
    ProjectDto? Project = null
);

/// <summary>One trigger sample the editor offers for a test run (<c>GET code-scripts/test-triggers</c>).</summary>
public sealed record TestTriggerDto(
    string Id,
    string ResponseKey,
    string? UserDisplayName,
    IReadOnlyDictionary<string, string> Variables
);

/// <summary>
/// One outward/mutating effect the real logic tried to perform during a dry-run, RECORDED instead of executed.
/// <c>Name</c> is the capability key (scripts) or the action type (pipelines); <c>ArgsPreview</c> is a short,
/// human-readable rendering of the arguments/config that would have been used.
/// </summary>
public sealed record CapturedEffectDto(string Name, string ArgsPreview);

/// <summary>
/// One row of a test-run timeline: everything the run would have done outwardly, in the order it happened.
/// <c>Seq</c> counts from 1; <c>Kind</c> is <c>chat</c>, <c>effect</c> or <c>console</c>; <c>Text</c> is the chat
/// message, the console line, or <c>name: argsPreview</c> for an effect.
/// </summary>
public sealed record TimelineEntryDto(int Seq, string Kind, string Text);

/// <summary>
/// The uniform result of a script or pipeline test-run (custom-code.md / commands-pipelines.md). The logic ran for
/// real; every outward/mutating effect was CAPTURED (see <see cref="CapturedEffects"/>) rather than committed, while
/// read-only calls (reads, conditions, template resolution, random draws) ran against the live services so the
/// dry-run stays realistic.
/// </summary>
public sealed record TestRunResultDto(
    bool Success,
    string? Error,
    long DurationMs,
    int HostCallCount,
    IReadOnlyList<CapturedEffectDto> CapturedEffects,
    IReadOnlyList<string> ChatOutput,
    IReadOnlyList<string> Log,
    IReadOnlyDictionary<string, string>? VariablesSet,
    IReadOnlyList<string>? Console
)
{
    /// <summary>Every effect, chat message and console line in the order it happened; empty when the run kind has none.</summary>
    public IReadOnlyList<TimelineEntryDto> Timeline { get; init; } = [];

    /// <summary>What each executed step did, in run order (pipeline test-runs only; empty for scripts).</summary>
    public IReadOnlyList<PipelineTraceStepDto> Trace { get; init; } = [];

    /// <summary>Pipeline test-runs only: <c>dry</c> (every outward action captured) or <c>live</c> (the real actions ran). Null for a script run.</summary>
    public string? Mode { get; init; }

    /// <summary>Live pipeline runs only: the action type of every step that ran for real, in run order. Empty for a dry run.</summary>
    public IReadOnlyList<string> RealSteps { get; init; } = [];

    /// <summary>Live pipeline runs only: output that could not be seen, such as an overlay or sound step with no browser source attached. Never a silent success.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Where in the author's own file a failed script run threw; null when the run passed or the place is unknown.</summary>
    public ScriptSourcePosition? ErrorPosition { get; init; }
}

/// <summary>
/// Executes a code-script's current version in CAPTURE mode (custom-code.md §6). The real sandbox runs the compiled
/// JS through the real host bridge, but every side-effecting capability (chat/tts/widget/storage-write/reward/
/// schedule/…) is recorded rather than dispatched; reads run for real. Never mutates the script row, the store, or
/// any external surface.
/// </summary>
public interface IScriptTestRunService
{
    Task<Result<TestRunResultDto>> RunAsync(
        Guid codeScriptId,
        ScriptTestRunRequest request,
        CancellationToken cancellationToken = default
    );
}

/// <summary>
/// Builds the per-execution <see cref="IScriptHostBridge"/> bound to one channel + trigger user (custom-code.md
/// §3.1). The single construction site for the fat host-dispatch bridge, shared by the live run orchestrator and
/// the capture-mode test-run so neither duplicates its wiring.
/// </summary>
public interface IScriptHostBridgeFactory
{
    IScriptHostBridge Create(
        Guid broadcasterId,
        string triggeringUserId,
        string triggeringPlatform,
        ScriptReplyTarget? replyTo,
        Guid? scriptId,
        Guid? chatChannelId = null
    );
}
