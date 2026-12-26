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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Platform;
using PipelineEntity = NomNomzBot.Domain.Commands.Entities.Pipeline;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>
/// <see cref="IScheduledPipelineService"/> over the <see cref="ScheduledPipelineTask"/> rows. Scheduling clamps
/// the delay to a safe range and (with a dedupe key) replaces the live pending row in place rather than stacking;
/// firing marks the row terminal BEFORE dispatch so a mid-dispatch crash can never re-fire, and a task overdue
/// beyond <see cref="StaleGrace"/> is expired instead of run (a long-late deferred action is wrong to fire). Fired
/// tasks are handed to the <see cref="IScheduledPipelineDispatcher"/>, which runs them in the background.
/// </summary>
public sealed class ScheduledPipelineService : IScheduledPipelineService
{
    /// <summary>Delay floor — a "deferred" run is never immediate.</summary>
    internal const int MinDelaySeconds = 1;

    /// <summary>Delay ceiling — 24h; a longer horizon is out of scope for a one-shot deferral.</summary>
    internal const int MaxDelaySeconds = 24 * 60 * 60;

    /// <summary>
    /// How late a due task may still fire. Under steady state the 5s sweep keeps lateness to seconds; this only
    /// bites after downtime — a task overdue by more than this (e.g. after a multi-hour outage) is EXPIRED, since
    /// running a timed revert / auto-hide long after its moment is worse than not running it.
    /// </summary>
    internal static readonly TimeSpan StaleGrace = TimeSpan.FromMinutes(10);

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private readonly IApplicationDbContext _db;
    private readonly IScheduledPipelineDispatcher _dispatcher;
    private readonly TimeProvider _clock;
    private readonly ILogger<ScheduledPipelineService> _logger;

    public ScheduledPipelineService(
        IApplicationDbContext db,
        IScheduledPipelineDispatcher dispatcher,
        TimeProvider clock,
        ILogger<ScheduledPipelineService> logger
    )
    {
        _db = db;
        _dispatcher = dispatcher;
        _clock = clock;
        _logger = logger;
    }

    public async Task<Result<ScheduledPipelineTaskDto>> ScheduleAsync(
        Guid broadcasterId,
        Guid pipelineId,
        int delaySeconds,
        IReadOnlyDictionary<string, string> variables,
        string triggeredByUserId,
        string triggeredByDisplayName,
        string? dedupeKey = null,
        string? triggeredByPlatform = null,
        CancellationToken cancellationToken = default
    )
    {
        string? pipelineName = await _db
            .Pipelines.Where(p => p.BroadcasterId == broadcasterId && p.Id == pipelineId)
            .Select(p => p.Name)
            .FirstOrDefaultAsync(cancellationToken);
        if (pipelineName is null)
            return Errors.NotFound<ScheduledPipelineTaskDto>("Pipeline", pipelineId.ToString());

        return await PersistAsync(
            broadcasterId,
            pipelineId,
            pipelineName,
            delaySeconds,
            variables,
            triggeredByUserId,
            triggeredByDisplayName,
            dedupeKey,
            triggeredByPlatform,
            cancellationToken
        );
    }

    public async Task<Result<ScheduledPipelineTaskDto>> ScheduleByNameAsync(
        Guid broadcasterId,
        string pipelineName,
        int delaySeconds,
        IReadOnlyDictionary<string, string> variables,
        string triggeredByUserId,
        string triggeredByDisplayName,
        string? dedupeKey = null,
        string? triggeredByPlatform = null,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(pipelineName))
            return Result.Failure<ScheduledPipelineTaskDto>(
                "A pipeline name is required.",
                "VALIDATION_FAILED"
            );

        string normalized = pipelineName.Trim();
        PipelineEntity? pipeline = await _db.Pipelines.FirstOrDefaultAsync(
            p =>
                p.BroadcasterId == broadcasterId
                && p.IsEnabled
                && p.Name.ToLower() == normalized.ToLower(),
            cancellationToken
        );
        if (pipeline is null)
            return Errors.NotFound<ScheduledPipelineTaskDto>("Pipeline", normalized);

        return await PersistAsync(
            broadcasterId,
            pipeline.Id,
            pipeline.Name,
            delaySeconds,
            variables,
            triggeredByUserId,
            triggeredByDisplayName,
            dedupeKey,
            triggeredByPlatform,
            cancellationToken
        );
    }

    public async Task<Result<ScheduledPipelineTaskDto>> ScheduleTargetAsync(
        Guid broadcasterId,
        BindingTarget target,
        int delaySeconds,
        IReadOnlyDictionary<string, string> variables,
        string triggeredByUserId,
        string triggeredByDisplayName,
        string? dedupeKey = null,
        string? triggeredByPlatform = null,
        CancellationToken cancellationToken = default
    )
    {
        Result valid = await BindingTargetBinder.ValidateAsync(
            _db,
            broadcasterId,
            target,
            cancellationToken
        );
        if (valid.IsFailure)
            return Result.Failure<ScheduledPipelineTaskDto>(valid.ErrorMessage!, valid.ErrorCode!);

        if (target.Kind == BindingTargetKind.Pipeline)
            return Guid.TryParse(target.Id, out Guid pipelineId) switch
            {
                true => await ScheduleAsync(
                    broadcasterId,
                    pipelineId,
                    delaySeconds,
                    variables,
                    triggeredByUserId,
                    triggeredByDisplayName,
                    dedupeKey,
                    triggeredByPlatform,
                    cancellationToken
                ),
                false => Result.Failure<ScheduledPipelineTaskDto>(
                    "A pipeline target needs a pipeline id.",
                    "VALIDATION_FAILED"
                ),
            };

        return await PersistAsync(
            broadcasterId,
            Guid.Empty,
            null,
            delaySeconds,
            variables,
            triggeredByUserId,
            triggeredByDisplayName,
            dedupeKey,
            triggeredByPlatform,
            cancellationToken,
            target
        );
    }

    public async Task<Result<ScheduledPipelineTaskDto>> ScheduleCommandByNameAsync(
        Guid broadcasterId,
        string commandName,
        int delaySeconds,
        IReadOnlyDictionary<string, string> variables,
        string triggeredByUserId,
        string triggeredByDisplayName,
        string? dedupeKey = null,
        string? triggeredByPlatform = null,
        CancellationToken cancellationToken = default
    )
    {
        string normalized = commandName.Trim().TrimStart('!').ToLowerInvariant();
        Guid commandId = await _db
            .Commands.Where(c =>
                c.BroadcasterId == broadcasterId
                && c.DeletedAt == null
                && c.NameNormalized == normalized
            )
            .Select(c => c.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (commandId == Guid.Empty)
            return Errors.NotFound<ScheduledPipelineTaskDto>("Command", normalized);

        return await ScheduleTargetAsync(
            broadcasterId,
            new(BindingTargetKind.Command, commandId.ToString()),
            delaySeconds,
            variables,
            triggeredByUserId,
            triggeredByDisplayName,
            dedupeKey,
            triggeredByPlatform,
            cancellationToken
        );
    }

    private async Task<Result<ScheduledPipelineTaskDto>> PersistAsync(
        Guid broadcasterId,
        Guid pipelineId,
        string? pipelineName,
        int delaySeconds,
        IReadOnlyDictionary<string, string> variables,
        string triggeredByUserId,
        string triggeredByDisplayName,
        string? dedupeKey,
        string? triggeredByPlatform,
        CancellationToken cancellationToken,
        BindingTarget? directTarget = null
    )
    {
        int clamped = Math.Clamp(delaySeconds, MinDelaySeconds, MaxDelaySeconds);
        DateTimeOffset now = _clock.GetUtcNow();
        DateTimeOffset dueAt = now.AddSeconds(clamped);
        string variablesJson = JsonSerializer.Serialize(
            variables.ToDictionary(kvp => kvp.Key, kvp => kvp.Value),
            JsonOpts
        );

        // Dedupe: an existing PENDING task with the same key is REPLACED in place (its due time + payload updated),
        // so re-scheduling the same deferred action never stacks a second run.
        ScheduledPipelineTask? existing = (dedupeKey is null) switch
        {
            true => null,
            false => await _db.ScheduledPipelineTasks.FirstOrDefaultAsync(
                t =>
                    t.BroadcasterId == broadcasterId
                    && t.DedupeKey == dedupeKey
                    && t.Status == ScheduledPipelineTaskStatus.Pending,
                cancellationToken
            ),
        };

        ScheduledPipelineTask task;
        if (existing is not null)
        {
            existing.PipelineName = pipelineName;
            existing.DueAt = dueAt;
            existing.VariablesJson = variablesJson;
            existing.TriggeredByUserId = triggeredByUserId;
            existing.TriggeredByDisplayName = triggeredByDisplayName;
            existing.TriggeredByPlatform = triggeredByPlatform;
            task = existing;
        }
        else
        {
            task = new()
            {
                Id = MonotonicGuid.Create(),
                BroadcasterId = broadcasterId,
                PipelineName = pipelineName,
                DueAt = dueAt,
                VariablesJson = variablesJson,
                TriggeredByUserId = triggeredByUserId,
                TriggeredByDisplayName = triggeredByDisplayName,
                TriggeredByPlatform = triggeredByPlatform,
                Status = ScheduledPipelineTaskStatus.Pending,
                DedupeKey = dedupeKey,
                CreatedAt = now,
            };
            _db.ScheduledPipelineTasks.Add(task);
        }

        // The binder writes the target columns; a reused (deduped) row sheds its previous target here too.
        BindingTargetBinder.ApplyTo(
            task,
            directTarget ?? new(BindingTargetKind.Pipeline, pipelineId.ToString()),
            null
        );

        await _db.SaveChangesAsync(cancellationToken);
        return Result.Success(ToDto(task));
    }

    public async Task<Result> CancelAsync(
        Guid broadcasterId,
        Guid taskId,
        CancellationToken cancellationToken = default
    )
    {
        ScheduledPipelineTask? task = await _db.ScheduledPipelineTasks.FirstOrDefaultAsync(
            t => t.BroadcasterId == broadcasterId && t.Id == taskId,
            cancellationToken
        );
        if (task is null)
            return Result.Failure($"Scheduled task '{taskId}' was not found.", "NOT_FOUND");

        if (task.Status != ScheduledPipelineTaskStatus.Pending)
            return Result.Success(); // already terminal — cancelling is idempotent

        task.Status = ScheduledPipelineTaskStatus.Cancelled;
        await _db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> CancelByDedupeKeyAsync(
        Guid broadcasterId,
        string dedupeKey,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(dedupeKey))
            return Result.Failure("A dedupe key is required.", "VALIDATION_FAILED");

        List<ScheduledPipelineTask> pending = await _db
            .ScheduledPipelineTasks.Where(t =>
                t.BroadcasterId == broadcasterId
                && t.DedupeKey == dedupeKey
                && t.Status == ScheduledPipelineTaskStatus.Pending
            )
            .ToListAsync(cancellationToken);

        foreach (ScheduledPipelineTask task in pending)
            task.Status = ScheduledPipelineTaskStatus.Cancelled;

        if (pending.Count > 0)
            await _db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<IReadOnlyList<ScheduledPipelineTaskDto>> ListPendingAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    )
    {
        List<ScheduledPipelineTask> pending = await _db
            .ScheduledPipelineTasks.Where(t =>
                t.BroadcasterId == broadcasterId && t.Status == ScheduledPipelineTaskStatus.Pending
            )
            .OrderBy(t => t.DueAt)
            .ToListAsync(cancellationToken);
        return [.. pending.Select(ToDto)];
    }

    public async Task<int> FireDueAsync(CancellationToken cancellationToken = default)
    {
        DateTimeOffset now = _clock.GetUtcNow();

        // Cross-tenant read: the sweeper runs in a background scope (no ambient tenant), so the tenant query
        // filter is a no-op and every channel's due rows are visible — the same shape RedemptionTimer uses.
        List<ScheduledPipelineTask> due = await _db
            .ScheduledPipelineTasks.Where(t =>
                t.Status == ScheduledPipelineTaskStatus.Pending && t.DueAt <= now
            )
            .OrderBy(t => t.DueAt)
            .ToListAsync(cancellationToken);
        if (due.Count == 0)
            return 0;

        DateTimeOffset staleBefore = now - StaleGrace;
        List<ScheduledPipelineTask> toDispatch = [];

        // Persist the terminal transition FIRST: a task marked fired here can never fire twice, even if the
        // dispatch below crashes the process — the row already reads terminal on the next sweep.
        foreach (ScheduledPipelineTask task in due)
        {
            task.FiredAt = now;
            if (task.DueAt < staleBefore)
            {
                task.Status = ScheduledPipelineTaskStatus.Expired;
                _logger.LogWarning(
                    "Scheduled pipeline {TaskId} for channel {Channel} was {Overdue} overdue — expired without firing",
                    task.Id,
                    task.BroadcasterId,
                    now - task.DueAt
                );
            }
            else
            {
                task.Status = ScheduledPipelineTaskStatus.Fired;
                toDispatch.Add(task);
            }
        }
        await _db.SaveChangesAsync(cancellationToken);

        // Hand the runs to the background dispatcher: the sweep returns at once, so one channel's slow
        // pipeline can never hold up the next sweep or another channel's due runs.
        foreach (ScheduledPipelineTask task in toDispatch)
            _dispatcher.Enqueue(
                new ScheduledPipelineRun(
                    task.Id,
                    task.PipelineName,
                    new PipelineRequest
                    {
                        BroadcasterId = task.BroadcasterId,
                        PipelineId = task.PipelineId,
                        TriggeredByUserId = task.TriggeredByUserId,
                        TriggeredByDisplayName = task.TriggeredByDisplayName,
                        TriggeredByPlatform = task.TriggeredByPlatform,
                        InitialVariables = VariablesOf(task),
                    },
                    DirectTargetOf(task)
                )
            );

        return due.Count;
    }

    // The command invoker reads the platform of the actor from this variable.
    private static Dictionary<string, string> VariablesOf(ScheduledPipelineTask task)
    {
        Dictionary<string, string> variables = DeserializeVariables(task.VariablesJson);
        if (task.TriggeredByPlatform is { } platform)
            variables["user.provider"] = platform;

        return variables;
    }

    private static Dictionary<string, string> DeserializeVariables(string variablesJson)
    {
        if (string.IsNullOrWhiteSpace(variablesJson))
            return new(StringComparer.OrdinalIgnoreCase);
        try
        {
            Dictionary<string, string>? parsed = JsonSerializer.Deserialize<
                Dictionary<string, string>
            >(variablesJson, JsonOpts);
            return (parsed is null) switch
            {
                true => new(StringComparer.OrdinalIgnoreCase),
                false => new Dictionary<string, string>(parsed, StringComparer.OrdinalIgnoreCase),
            };
        }
        catch (JsonException)
        {
            return new(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static ScheduledPipelineTaskDto ToDto(ScheduledPipelineTask t) =>
        new(
            t.Id,
            t.PipelineId,
            t.PipelineName,
            t.DueAt,
            t.Status,
            t.DedupeKey,
            t.TriggeredByDisplayName,
            t.CreatedAt,
            t.GetBindingTarget()
        );

    /// <summary>The target the invoker runs directly: set for a command or action, null for a pipeline run.</summary>
    private static BindingTarget? DirectTargetOf(ScheduledPipelineTask t) =>
        t.TargetKind == BindingTargetKind.Pipeline ? null : t.GetBindingTarget();
}
