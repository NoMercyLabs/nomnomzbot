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

using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.CustomCode.Enums;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Application.Contracts.CustomCode;

/// <summary>Which sandbox backend an executor adapter provides (custom-code.md §4).</summary>
public enum ScriptRuntimeKind
{
    Jint,
    Wasmtime,
}

/// <summary>The per-execution resource clamp (custom-code.md §4; defaults in code-execution-sandbox.md §5.1).</summary>
public sealed record ScriptResourceBudget(
    int WallClockMs,
    int MaxHostCalls,
    long MaxFuelOrStatements,
    long MaxMemoryBytes,
    long MaxOutputBytes,
    long MaxEgressBytes,
    int MaxHostCallMs
)
{
    /// <summary>
    /// The safety baseline applied to every tenant (sandbox §5.1, self-host/Jint column). WallClockMs bounds
    /// the script's OWN run time: its statements, its bootstrap and its NomNomz.time.sleep pauses. The time spent
    /// waiting inside a host call (tts.speak, chat.send, http.fetch) is not script time: it pauses that budget
    /// and is not metered, and each call is bounded by its own MaxHostCallMs deadline instead. On the box one
    /// tts.speak clip on the default voice waits 7-15 s, so a three-line hug script spent its whole 8 s inside
    /// one host call and failed (`Execution exceeded its time budget`, 9 of 14 runs on a real channel,
    /// 2026-10-29). One run therefore stays bounded by <see cref="MaxRunMs"/>.
    /// </summary>
    public static ScriptResourceBudget Baseline { get; } =
        new(
            WallClockMs: 8000,
            MaxHostCalls: 64,
            MaxFuelOrStatements: 200_000,
            MaxMemoryBytes: 64L * 1024 * 1024,
            MaxOutputBytes: 8 * 1024,
            MaxEgressBytes: 256L * 1024,
            MaxHostCallMs: 15_000
        );

    /// <summary>The longest one run can take in wall time: its own budget plus every host call at its deadline.</summary>
    public long MaxRunMs => WallClockMs + (long)MaxHostCalls * MaxHostCallMs;
}

/// <summary>Value snapshot of the script's inputs — NO PII (internal ids only) (custom-code.md §4).</summary>
public sealed record ScriptInputs(
    string TriggeredByUserId,
    string TriggeredByDisplayName,
    IReadOnlyList<string> Args,
    IReadOnlyDictionary<string, string> Variables,
    string SettingsJson = "{}"
);

/// <summary>Built by the runner, passed to the executor — copied/owned values only (custom-code.md §4).</summary>
public sealed record ScriptExecutionRequest(
    string ExecutionId,
    string CompiledJs,
    string CompiledHash,
    ScriptInputs Inputs,
    ScriptResourceBudget Budget,
    Action<string>? OnConsoleLine = null,
    Action<string>? OnBotSend = null
);

/// <summary>The capability surface handed to the sandbox — descriptors only, zero delegates (custom-code.md §4).</summary>
public sealed record ScriptCapabilityGrant(
    Guid BroadcasterId,
    IReadOnlyList<ScriptCapabilityDescriptor> Granted
);

public sealed record ScriptCapabilityDescriptor(
    string Key,
    string FloorTier,
    string FeatureFlagKey,
    bool SideEffecting
);

/// <summary>
/// The executor's value-typed result + accounting (custom-code.md §4). [ElapsedMs] is the script's own run
/// time (the metered number); [HostWaitMs] is the time it spent waiting inside host calls, so the wall time of
/// the run is the sum of the two. [LogLines] are the script's own <c>console.*</c> lines in order, capped, kept
/// even when the run fails.
/// </summary>
public sealed record ScriptExecutionOutcomeResult(
    ScriptExecutionOutcome Outcome,
    long ElapsedMs,
    int HostCallCount,
    IReadOnlyDictionary<string, string> VariablesOut,
    string? ChatOutput,
    bool StopPipeline,
    string? ErrorMessage,
    IReadOnlyList<string> LogLines,
    ScriptSourcePosition? ErrorPosition = null,
    long HostWaitMs = 0,
    IReadOnlyList<HostCallRecord>? HostCalls = null,
    RunFailureShape? FailureShape = null
);

/// <summary>The result of compiling+validating a script at save time (custom-code.md §4).</summary>
public sealed record ScriptCompilation(
    string CompiledJs,
    string CompiledHash,
    IReadOnlyList<string> DeclaredCapabilities
);

/// <summary>
/// The pipeline-step inputs to one script run (custom-code.md §4) — value snapshot, no PII. [ReplyTo] is set
/// only when a chat message started the run, so <c>chat.reply</c> can thread under it.
/// </summary>
public sealed record ScriptInvocation(
    string ExecutionId,
    string TriggeredByUserId,
    string TriggeredByDisplayName,
    IReadOnlyList<string> Args,
    IReadOnlyDictionary<string, string> Variables,
    ScriptReplyTarget? ReplyTo = null,
    string TriggeredByPlatform = AuthEnums.Platform.Twitch
);

/// <summary>The chat message a script's <c>chat.reply</c> answers, and who wrote it (for the @mention fallback).</summary>
public sealed record ScriptReplyTarget(string MessageId, string DisplayName);

/// <summary>What <see cref="IScriptRunner"/> returns to the run_code action (custom-code.md §4).</summary>
public sealed record ScriptRunResult(
    ScriptExecutionOutcome Outcome,
    IReadOnlyDictionary<string, string> VariablesOut,
    string? Output,
    bool StopPipeline,
    string? ErrorMessage,
    ScriptDenialReason? DenialReason,
    ScriptSourcePosition? ErrorPosition = null,
    IReadOnlyList<HostCallRecord>? HostCalls = null,
    RunFailureShape? FailureShape = null
);

/// <summary>The sandbox exec-ms quota verdict for a period (custom-code.md §4). <c>LimitMs</c> -1 = unlimited.</summary>
public sealed record QuotaCheck(
    bool Allowed,
    long LimitMs,
    long UsedMs,
    DateTime PeriodStart,
    DateTime PeriodEnd
);

/// <summary>
/// The host trampoline a granted <c>bot.*</c> import binds to — primitive-in / primitive-out only
/// (custom-code.md §3.1). The token is the per-execution watchdog token.
/// </summary>
public delegate string? HostImportDelegate(
    string capabilityKey,
    IReadOnlyList<string> args,
    CancellationToken ct
);

/// <summary>
/// Resolves the host-side dispatch delegate for one granted capability key (custom-code.md §3.1). Host-side only;
/// the returned delegate never crosses into guest memory.
/// </summary>
public interface IScriptHostBridge
{
    HostImportDelegate Resolve(string capabilityKey);

    /// <summary>Why the last host call was refused, or null when it answered. Reading it is not a host call;
    /// the run history records it beside the call (S-RUN-FAILURE-SHAPE).</summary>
    string? LastErrorMessage => null;
}

/// <summary>
/// The single sandbox boundary (custom-code.md §3.1). Compiles/validates at save time and executes compiled JS
/// once under a grant + budget. NEVER throws sandbox escapes outward — a denial / exceeded budget / fault maps to
/// the matching <see cref="ScriptExecutionOutcome"/> (fail-closed).
/// </summary>
public interface IScriptExecutor
{
    ScriptRuntimeKind Runtime { get; }

    Task<Result<ScriptCompilation>> CompileAsync(
        string sourceCode,
        CancellationToken cancellationToken = default
    );

    Task<Result<ScriptExecutionOutcomeResult>> ExecuteAsync(
        ScriptExecutionRequest request,
        ScriptCapabilityGrant grant,
        IScriptHostBridge bridge,
        CancellationToken cancellationToken = default
    );
}
