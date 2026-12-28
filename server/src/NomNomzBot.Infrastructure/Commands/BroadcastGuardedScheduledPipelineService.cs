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
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Infrastructure.Obs;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>
/// Every pipeline that a person schedules passes here: see <see cref="BroadcastPipelineGuard"/>. A run that
/// schedules the next one has no person behind it and passes.
/// </summary>
public sealed class BroadcastGuardedScheduledPipelineService(
    [FromKeyedServices(BroadcastPipelineGuard.Unguarded)] IScheduledPipelineService inner,
    BroadcastPipelineGuard guard
) : IScheduledPipelineService
{
    public Task<Result<ScheduledPipelineTaskDto>> ScheduleAsync(
        Guid broadcasterId,
        Guid pipelineId,
        int delaySeconds,
        IReadOnlyDictionary<string, string> variables,
        string triggeredByUserId,
        string triggeredByDisplayName,
        string? dedupeKey = null,
        string? triggeredByPlatform = null,
        CancellationToken cancellationToken = default
    ) =>
        guard
            .CheckNewAsync(broadcasterId, target: null, pipelineId, cancellationToken)
            .ThenAsync(() =>
                inner.ScheduleAsync(
                    broadcasterId,
                    pipelineId,
                    delaySeconds,
                    variables,
                    triggeredByUserId,
                    triggeredByDisplayName,
                    dedupeKey,
                    triggeredByPlatform,
                    cancellationToken
                )
            );

    public Task<Result<ScheduledPipelineTaskDto>> ScheduleByNameAsync(
        Guid broadcasterId,
        string pipelineName,
        int delaySeconds,
        IReadOnlyDictionary<string, string> variables,
        string triggeredByUserId,
        string triggeredByDisplayName,
        string? dedupeKey = null,
        string? triggeredByPlatform = null,
        CancellationToken cancellationToken = default
    ) =>
        CheckNameAsync(broadcasterId, "pipeline", pipelineName, cancellationToken)
            .ThenAsync(() =>
                inner.ScheduleByNameAsync(
                    broadcasterId,
                    pipelineName,
                    delaySeconds,
                    variables,
                    triggeredByUserId,
                    triggeredByDisplayName,
                    dedupeKey,
                    triggeredByPlatform,
                    cancellationToken
                )
            );

    public Task<Result<ScheduledPipelineTaskDto>> ScheduleTargetAsync(
        Guid broadcasterId,
        BindingTarget target,
        int delaySeconds,
        IReadOnlyDictionary<string, string> variables,
        string triggeredByUserId,
        string triggeredByDisplayName,
        string? dedupeKey = null,
        string? triggeredByPlatform = null,
        CancellationToken cancellationToken = default
    ) =>
        guard
            .CheckNewAsync(broadcasterId, target, pipelineId: null, cancellationToken)
            .ThenAsync(() =>
                inner.ScheduleTargetAsync(
                    broadcasterId,
                    target,
                    delaySeconds,
                    variables,
                    triggeredByUserId,
                    triggeredByDisplayName,
                    dedupeKey,
                    triggeredByPlatform,
                    cancellationToken
                )
            );

    public Task<Result<ScheduledPipelineTaskDto>> ScheduleCommandByNameAsync(
        Guid broadcasterId,
        string commandName,
        int delaySeconds,
        IReadOnlyDictionary<string, string> variables,
        string triggeredByUserId,
        string triggeredByDisplayName,
        string? dedupeKey = null,
        string? triggeredByPlatform = null,
        CancellationToken cancellationToken = default
    ) =>
        CheckNameAsync(broadcasterId, "command", commandName, cancellationToken)
            .ThenAsync(() =>
                inner.ScheduleCommandByNameAsync(
                    broadcasterId,
                    commandName,
                    delaySeconds,
                    variables,
                    triggeredByUserId,
                    triggeredByDisplayName,
                    dedupeKey,
                    triggeredByPlatform,
                    cancellationToken
                )
            );

    public Task<Result> CancelAsync(
        Guid broadcasterId,
        Guid taskId,
        CancellationToken cancellationToken = default
    ) => inner.CancelAsync(broadcasterId, taskId, cancellationToken);

    public Task<Result> CancelByDedupeKeyAsync(
        Guid broadcasterId,
        string dedupeKey,
        CancellationToken cancellationToken = default
    ) => inner.CancelByDedupeKeyAsync(broadcasterId, dedupeKey, cancellationToken);

    public Task<IReadOnlyList<ScheduledPipelineTaskDto>> ListPendingAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    ) => inner.ListPendingAsync(broadcasterId, cancellationToken);

    public Task<int> FireDueAsync(CancellationToken cancellationToken = default) =>
        inner.FireDueAsync(cancellationToken);

    // Scheduling by name is the same question as a step that schedules by name.
    private Task<Result> CheckNameAsync(
        Guid channel,
        string field,
        string name,
        CancellationToken ct
    ) =>
        guard.CheckStepsAsync(
            channel,
            [
                new()
                {
                    Type = "schedule_pipeline",
                    Parameters = new() { [field] = JsonSerializer.SerializeToElement(name) },
                },
            ],
            pipelineName: null,
            ct
        );
}
