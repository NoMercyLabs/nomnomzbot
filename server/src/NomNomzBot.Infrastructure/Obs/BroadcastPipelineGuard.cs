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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Infrastructure.Platform;
using PipelineEntity = NomNomzBot.Domain.Commands.Entities.Pipeline;

namespace NomNomzBot.Infrastructure.Obs;

/// <summary>
/// The one answer to "does this reach a step that can start, stop or pause the stream or a recording, and may
/// this person decide about that?". Every save that points at a pipeline, command or action asks it. It loads
/// the pipelines of the channel and of its main channel once per question, and only for a person without the right.
/// </summary>
public sealed class BroadcastPipelineGuard(IApplicationDbContext db, ObsBroadcastRight broadcast)
{
    /// <summary>The key of the service behind a guard. Only that guard asks for it.</summary>
    public const string Unguarded = "unguarded";

    /// <summary>The channel of a text id. An id that is no channel gets its refusal from the service itself.</summary>
    public static Guid ChannelOf(string broadcasterId) =>
        Guid.TryParse(broadcasterId, out Guid channel) switch
        {
            true => channel,
            false => Guid.Empty,
        };

    /// <summary>True for the streamer, for a helper with the right, and for the bot itself.</summary>
    public async Task<bool> MayDecideAsync(Guid channel, CancellationToken ct) =>
        channel == Guid.Empty || await broadcast.IsHeldAsync(channel, ct);

    /// <summary>Refuses a new trigger that can run a broadcast step.</summary>
    public Task<Result> CheckNewAsync(
        Guid channel,
        BindingTarget? target,
        Guid? pipelineId,
        CancellationToken ct
    ) => CheckTargetsAsync(channel, [target, PipelineTarget(pipelineId)], ct);

    /// <summary>Refuses when one of the targets reaches a broadcast step.</summary>
    public Task<Result> CheckTargetsAsync(
        Guid channel,
        IReadOnlyList<BindingTarget?> targets,
        CancellationToken ct
    ) => CheckAsync(channel, walk => First(targets.Select(walk.Target)), ct);

    /// <summary>
    /// Refuses a change to who can use a saved trigger, or how, when the trigger reaches a broadcast step before
    /// or after the change. A row that is not there yet counts as an empty one.
    /// </summary>
    internal async Task<Result> CheckUpdateAsync<TRow>(
        Guid channel,
        IQueryable<TRow> stored,
        TriggerUpdate update,
        CancellationToken ct
    )
        where TRow : class, IBindingTargetHolder, new()
    {
        if (await MayDecideAsync(channel, ct))
            return Result.Success();
        TRow row = await stored.AsNoTracking().FirstOrDefaultAsync(ct) ?? new TRow();
        return update.Changes(row) switch
        {
            true => await CheckTargetsAsync(channel, update.TargetsAfter(row), ct),
            false => Result.Success(),
        };
    }

    /// <summary>Refuses steps that are, or lead to, a broadcast step.</summary>
    public Task<Result> CheckStepsAsync(
        Guid channel,
        IReadOnlyList<ActionDefinition> steps,
        string? pipelineName,
        CancellationToken ct
    ) => CheckAsync(channel, walk => walk.Steps(steps, pipelineName), ct);

    /// <summary>Refuses new steps for a saved pipeline when its old or its new steps reach a broadcast step.</summary>
    public Task<Result> CheckPipelineAsync(
        Guid channel,
        PipelineIdentity pipeline,
        IReadOnlyList<ActionDefinition> newSteps,
        CancellationToken ct
    ) =>
        CheckAsync(
            channel,
            walk => walk.Target(PipelineTarget(pipeline.Id)) ?? walk.Steps(newSteps, pipeline.Name),
            ct
        );

    /// <summary>Refuses a new name for a broadcast pipeline when a saved step already schedules that name.</summary>
    public async Task<Result> CheckRenameAsync(
        Guid channel,
        Guid pipelineId,
        string newName,
        CancellationToken ct
    )
    {
        Result reach = await CheckTargetsAsync(channel, [PipelineTarget(pipelineId)], ct);
        if (reach.IsSuccess)
            return reach;
        return await new ScheduledPipelineNames(db).ContainsAsync(channel, newName, ct) switch
        {
            true => reach,
            false => Result.Success(),
        };
    }

    /// <summary>Refuses, without a search, something that can start every pipeline of the channel.</summary>
    public async Task<Result> CheckEverythingAsync(Guid channel, CancellationToken ct) =>
        await MayDecideAsync(channel, ct) switch
        {
            true => Result.Success(),
            false => Refusal("This"),
        };

    private async Task<Result> CheckAsync(
        Guid channel,
        Func<BroadcastSearch, BroadcastStepFound?> search,
        CancellationToken ct
    )
    {
        // The right comes first: the streamer and the bot itself never pay for the search.
        if (await MayDecideAsync(channel, ct))
            return Result.Success();
        return search(await LoadAsync(channel, ct)) switch
        {
            null => Result.Success(),
            { Pipeline: null } => Refusal("This"),
            { Pipeline: { } name } => Refusal($"The pipeline '{name}'"),
        };
    }

    private static Result Refusal(string subject) =>
        Result.Failure(
            $"{subject} can start, stop or pause the stream or a recording. Only someone with the broadcast control permission (obs:control:broadcast) can change what runs it.",
            "FORBIDDEN"
        );

    private static BindingTarget? PipelineTarget(Guid? id) =>
        id switch
        {
            { } pipeline => new(BindingTargetKind.Pipeline, pipeline.ToString()),
            null => null,
        };

    private static BroadcastStepFound? First(IEnumerable<BroadcastStepFound?> found) =>
        found.FirstOrDefault(step => step is not null);

    private async Task<BroadcastSearch> LoadAsync(Guid channel, CancellationToken ct)
    {
        List<Guid> channels = await ConfigOwner.OwnAndConfigAsync(db, channel, ct);
        List<PipelineEntity> pipelines = await db
            .Pipelines.AsNoTracking()
            .IgnoreQueryFilters()
            .Where(pipeline =>
                channels.Contains(pipeline.BroadcasterId) && pipeline.DeletedAt == null
            )
            .ToListAsync(ct);
        List<PipelineStep> rows = await db
            .PipelineSteps.AsNoTracking()
            .IgnoreQueryFilters()
            .Where(step => channels.Contains(step.BroadcasterId))
            .ToListAsync(ct);
        List<Command> commands = await db
            .Commands.AsNoTracking()
            .IgnoreQueryFilters()
            .Where(command => channels.Contains(command.BroadcasterId) && command.DeletedAt == null)
            .ToListAsync(ct);
        return new(pipelines, rows.ToLookup(step => step.PipelineId), commands);
    }
}

/// <summary>A saved pipeline as a refusal names it.</summary>
public readonly record struct PipelineIdentity(Guid Id, string Name);
