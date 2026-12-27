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

using System.Text.Json;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Commands.TestFire;

/// <summary>
/// The pipeline engine of a preview: it lists the steps of the saved graph and runs none of them.
/// </summary>
[RegisteredByHand]
internal sealed class PreviewPipelineEngine : IPipelineEngine
{
    public Task<PipelineExecutionResult> ExecuteAsync(
        PipelineRequest request,
        CancellationToken ct = default
    ) =>
        Task.FromResult(
            new PipelineExecutionResult
            {
                ExecutionId = "preview",
                Outcome = PipelineOutcome.Completed,
                Duration = TimeSpan.Zero,
                StepLogs = ListSteps(request.PipelineJson),
            }
        );

    public Task CancelAllForChannelAsync(Guid broadcasterId) => Task.CompletedTask;

    public int GetActiveCountForChannel(Guid broadcasterId) => 0;

    public Task<Result<string?>> RunInlineSubPipelineAsync(
        PipelineExecutionContext callerCtx,
        Guid targetPipelineId,
        IReadOnlyList<string>? args,
        IReadOnlyDictionary<string, string>? namedArgs = null,
        CancellationToken ct = default
    ) => Task.FromResult(Result.Success<string?>(null));

    public Task<PipelineExecutionResult> ResumeAsync(
        Guid runStateId,
        CancellationToken ct = default
    ) => throw new NotSupportedException("A preview starts no run, so it has none to resume.");

    public Task<int> ResumeSuspendedRunsForEventAsync(
        Guid broadcasterId,
        string eventName,
        IReadOnlyDictionary<string, string> eventData,
        CancellationToken ct = default
    ) => Task.FromResult(0);

    public Task<int> ResumeTimedOutWaitsAsync(CancellationToken ct = default) => Task.FromResult(0);

    private static List<StepExecutionLog> ListSteps(string graphJson)
    {
        PipelineDefinition? definition;
        try
        {
            definition = JsonSerializer.Deserialize<PipelineDefinition>(graphJson);
        }
        catch (JsonException)
        {
            return [];
        }

        return
        [
            .. (definition?.Steps ?? []).Select(
                (step, index) =>
                    new StepExecutionLog
                    {
                        StepIndex = index,
                        ActionType = step.Action.Type,
                        Succeeded = true,
                        Duration = TimeSpan.Zero,
                    }
            ),
        ];
    }
}
