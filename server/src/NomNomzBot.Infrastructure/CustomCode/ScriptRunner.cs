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
using Newtonsoft.Json;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.CustomCode.Entities;
using NomNomzBot.Domain.CustomCode.Enums;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.CustomCode;

/// <summary>
/// Orchestrates one sandboxed script run (custom-code.md §3.5): loads the active valid version, executes it through
/// the hardened <see cref="IScriptExecutor"/>, and records <c>LastRanAt</c>/<c>LastRuntimeError</c>. Fail-closed:
/// a disabled / version-less / non-valid script never reaches the executor. The capability broker assembles the
/// deny-by-default grant from the version's declared capabilities (a disallowed one denies the whole run) and the
/// per-tenant exec-ms meter gates + records sandbox usage.
/// </summary>
public sealed class ScriptRunner(
    IApplicationDbContext db,
    IScriptExecutor executor,
    IScriptCapabilityBroker broker,
    IScriptExecutionMeter meter,
    IScriptHostBridgeFactory bridgeFactory,
    TimeProvider clock,
    ScriptResourceBudget? budget = null,
    ICurrentTenantService? tenant = null
) : IScriptRunner
{
    // The budget every run is clamped to. It is also the value a limit failure records, so what the run
    // history says was in force is what was in force.
    private readonly ScriptResourceBudget _budget = budget ?? ScriptResourceBudget.Baseline;

    public async Task<Result<ScriptRunResult>> RunAsync(
        Guid codeScriptId,
        Guid channelId,
        ScriptInvocation invocation,
        CancellationToken cancellationToken = default
    )
    {
        // A linked YouTube or Kick channel runs the scripts of its owner channel, so the whole run reads
        // and writes as that channel. The request gets its own channel back afterwards.
        Guid owner = await ConfigOwner.ResolveAsync(db, channelId, cancellationToken);
        Guid? requesting = tenant?.BroadcasterId;
        ICurrentTenantService? switched = requesting is null ? null : tenant;
        switched?.SetTenant(owner);
        try
        {
            return await RunOwnedAsync(
                codeScriptId,
                owner,
                channelId,
                invocation,
                cancellationToken
            );
        }
        finally
        {
            if (requesting is { } previous)
                switched?.SetTenant(previous);
        }
    }

    private async Task<Result<ScriptRunResult>> RunOwnedAsync(
        Guid codeScriptId,
        Guid owner,
        Guid channelId,
        ScriptInvocation invocation,
        CancellationToken cancellationToken
    )
    {
        CodeScript? script = await db.CodeScripts.FirstOrDefaultAsync(
            s => s.Id == codeScriptId && s.BroadcasterId == owner && s.DeletedAt == null,
            cancellationToken
        );
        if (script is null)
            return Result.Failure<ScriptRunResult>("Script not found.", "NOT_FOUND");

        // A library has no trigger and never runs; other scripts import its code.
        if (CodeScriptKinds.IsLibrary(script.Kind))
            return Result.Failure<ScriptRunResult>("A library never runs.", "SCRIPT_IS_LIBRARY");

        if (!script.IsEnabled)
        {
            await RecordRefusalAsync(script, "Script is disabled.", cancellationToken);
            return Faulted(
                "Script is disabled.",
                ScriptDenialReason.ScriptDisabled,
                new(RunFailureKind.Permission)
            );
        }

        // Meter-gate: refuse before execution when the tenant is over its sandbox-exec-ms budget, or when the
        // budget cannot be checked at all (fail-closed: an unmetered run is never allowed).
        Result<QuotaCheck> budget = await meter.CheckSandboxBudgetAsync(
            script.BroadcasterId,
            cancellationToken
        );
        if (budget.IsFailure)
            return await DeniedByQuotaAsync(
                script,
                "Sandbox execution quota could not be verified, so the script was not run.",
                new(RunFailureKind.Permission),
                cancellationToken
            );
        if (ScriptPlanGate.IsExcluded(budget.Value))
            return await DeniedByQuotaAsync(
                script,
                ScriptPlanGate.Refusal.ErrorMessage!,
                new(RunFailureKind.Permission),
                cancellationToken
            );
        if (!budget.Value.Allowed)
            return await DeniedByQuotaAsync(
                script,
                "Sandbox execution quota exhausted for this period.",
                new(RunFailureKind.Limit, "sandbox.exec_ms", budget.Value.LimitMs),
                cancellationToken
            );

        CodeScriptVersion? version = script.CurrentVersionId switch
        {
            { } versionId => await db.CodeScriptVersions.FirstOrDefaultAsync(
                v => v.Id == versionId,
                cancellationToken
            ),
            _ => null,
        };
        if (version is null || version.ValidationStatus != "valid" || version.CompiledJs is null)
        {
            await RecordRefusalAsync(
                script,
                "Script has no valid published version.",
                cancellationToken
            );
            return Faulted(
                "Script has no valid published version.",
                ScriptDenialReason.VersionInvalid,
                new(RunFailureKind.ScriptError)
            );
        }

        ScriptExecutionRequest request = new(
            invocation.ExecutionId,
            version.CompiledJs,
            version.CompiledHash ?? string.Empty,
            new(
                invocation.TriggeredByUserId,
                invocation.TriggeredByDisplayName,
                invocation.Args,
                invocation.Variables,
                CodeScriptSettings.Effective(version.SettingsSchemaJson, script.SettingsJson)
            ),
            _budget
        );
        // Deny-by-default grant: the broker validates the version's declared capabilities against the catalogue
        // + feature-flag gates. A disallowed capability denies the whole run (fail-closed).
        List<string> declared =
            JsonConvert.DeserializeObject<List<string>>(version.DeclaredCapabilitiesJson) ?? [];
        Result<ScriptCapabilityGrant> grantResult = await broker.BuildGrantAsync(
            script.BroadcasterId,
            declared,
            cancellationToken
        );
        if (grantResult.IsFailure)
        {
            await RecordRefusalAsync(script, grantResult.ErrorMessage, cancellationToken);
            return Result.Success(
                new ScriptRunResult(
                    ScriptExecutionOutcome.Denied,
                    new Dictionary<string, string>(),
                    Output: null,
                    StopPipeline: false,
                    ErrorMessage: grantResult.ErrorMessage,
                    DenialReason: ScriptDenialReason.CapabilityDenied,
                    FailureShape: new(RunFailureKind.Permission)
                )
            );
        }

        IScriptHostBridge bridge = bridgeFactory.Create(
            script.BroadcasterId,
            new(
                invocation.TriggeredByUserId,
                invocation.TriggeredByPlatform,
                invocation.TriggeredByDisplayName,
                ViewerStandingClaims.BitsOf(invocation.Variables)
            ),
            invocation.ReplyTo,
            script.Id,
            chatChannelId: channelId == owner ? null : channelId
        );
        Result<ScriptExecutionOutcomeResult> executed = await executor.ExecuteAsync(
            request,
            grantResult.Value,
            bridge,
            cancellationToken
        );
        if (executed.IsFailure)
            return Result.Failure<ScriptRunResult>(
                executed.ErrorMessage ?? "The script could not be run.",
                executed.ErrorCode ?? "SCRIPT_EXECUTION_FAILED"
            );
        ScriptExecutionOutcomeResult outcome = executed.Value;

        script.LastRanAt = clock.GetUtcNow().UtcDateTime;
        script.LastRuntimeError =
            outcome.Outcome == ScriptExecutionOutcome.Success ? null : outcome.ErrorMessage;
        await db.SaveChangesAsync(cancellationToken);

        // Meter-record: accumulate this run's elapsed ms into the tenant's period usage.
        await meter.RecordSandboxUsageAsync(
            script.BroadcasterId,
            outcome.ElapsedMs,
            invocation.ExecutionId,
            cancellationToken
        );

        ScriptDenialReason? denial = (outcome.Outcome == ScriptExecutionOutcome.Denied) switch
        {
            true => ScriptDenialReason.CapabilityDenied,
            false => null,
        };
        return Result.Success(
            new ScriptRunResult(
                outcome.Outcome,
                outcome.VariablesOut,
                outcome.ChatOutput,
                outcome.StopPipeline,
                outcome.ErrorMessage,
                denial,
                outcome.ErrorPosition,
                outcome.HostCalls,
                outcome.FailureShape
            )
        );
    }

    private static Result<ScriptRunResult> Faulted(
        string message,
        ScriptDenialReason reason,
        RunFailureShape shape
    ) =>
        Result.Success(
            new ScriptRunResult(
                ScriptExecutionOutcome.Faulted,
                new Dictionary<string, string>(),
                Output: null,
                StopPipeline: false,
                ErrorMessage: message,
                DenialReason: reason,
                FailureShape: shape
            )
        );

    // A refused run still leaves its time and reason on the script, where the owner looks.
    private async Task RecordRefusalAsync(CodeScript script, string? reason, CancellationToken ct)
    {
        script.LastRanAt = clock.GetUtcNow().UtcDateTime;
        script.LastRuntimeError = reason;
        await db.SaveChangesAsync(ct);
    }

    private async Task<Result<ScriptRunResult>> DeniedByQuotaAsync(
        CodeScript script,
        string message,
        RunFailureShape shape,
        CancellationToken ct
    )
    {
        await RecordRefusalAsync(script, message, ct);
        return Result.Success(
            new ScriptRunResult(
                ScriptExecutionOutcome.Denied,
                new Dictionary<string, string>(),
                Output: null,
                StopPipeline: false,
                ErrorMessage: message,
                DenialReason: ScriptDenialReason.QuotaExceeded,
                FailureShape: shape
            )
        );
    }
}
