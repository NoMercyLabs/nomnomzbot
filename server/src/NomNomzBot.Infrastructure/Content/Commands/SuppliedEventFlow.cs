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
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Infrastructure.Commands;

namespace NomNomzBot.Infrastructure.Content.Commands;

/// <summary>One step of a supplied flow, before it belongs to a pipeline.</summary>
internal sealed record SuppliedStep(
    string ActionType,
    string ConfigJson,
    bool ContinueOnError = false
);

/// <summary>
/// The pipeline the bot supplies for one event. The seeders and the reset both bind it here, so a channel has
/// one supplied pipeline per event however often either of them runs. The step builder takes the pipeline id,
/// the channel id and the personality of the channel.
/// </summary>
internal sealed record SuppliedEventFlow(
    string EventType,
    string PipelineName,
    string Description,
    Func<Guid, Guid, string?, List<PipelineStep>> BuildSteps
)
{
    private const string EventTrigger = "event";

    private static IReadOnlyList<SuppliedEventFlow> All =>
        [
            RaidCommitFlowSeeder.Flow,
            RaidStartFlowSeeder.Flow,
            RaidResponseFlowSeeder.Flow,
            CheerResponseFlowSeeder.Flow,
        ];

    /// <summary>The supplied flow of an event, or null for an event that starts with a chat line.</summary>
    public static SuppliedEventFlow? For(string eventType) =>
        All.FirstOrDefault(flow => flow.EventType == eventType);

    /// <summary>The rows of a plain step list, in order.</summary>
    public static List<PipelineStep> Rows(
        Guid pipelineId,
        Guid channelId,
        IEnumerable<SuppliedStep> steps
    ) =>
        [
            .. steps.Select(
                (step, order) =>
                    new PipelineStep
                    {
                        Id = Guid.CreateVersion7(),
                        PipelineId = pipelineId,
                        BroadcasterId = channelId,
                        ActionType = step.ActionType,
                        ConfigJson = step.ConfigJson,
                        ContinueOnError = step.ContinueOnError,
                        Order = order,
                        IsEnabled = true,
                    }
            ),
        ];

    /// <summary>The action graph of this flow in the default tone, from the step list a channel gets.</summary>
    public string GraphJson() =>
        PipelineGraphBuilder.BuildGraphJson(BuildSteps(Guid.Empty, Guid.Empty, null));

    /// <summary>
    /// The supplied pipeline the channel already has: the bound one first, else the oldest. A pipeline that only
    /// shares the name and is not made for an event is the streamer's own, and counts only while it is bound.
    /// </summary>
    public Task<Pipeline?> FindPipelineAsync(
        IApplicationDbContext db,
        EventResponse response,
        CancellationToken ct
    )
    {
        Guid channelId = response.BroadcasterId;
        Guid boundId = response.PipelineId ?? Guid.Empty;
        return db
            .Pipelines.Where(pipeline =>
                pipeline.BroadcasterId == channelId
                && pipeline.Name == PipelineName
                && (pipeline.Id == boundId || pipeline.TriggerKind == EventTrigger)
            )
            .OrderByDescending(pipeline => pipeline.Id == boundId)
            .ThenBy(pipeline => pipeline.CreatedAt)
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>
    /// Points the response at the supplied pipeline and turns it on. The pipeline the channel has is used again
    /// with the streamer's edits in it; it is only built when it is missing or empty. The caller decides
    /// <see cref="EventResponse.FollowsPlatformDefault"/> and saves.
    /// </summary>
    public async Task<Pipeline> BindAsync(
        IApplicationDbContext db,
        EventResponse response,
        CancellationToken ct
    )
    {
        Pipeline? pipeline = await FindPipelineAsync(db, response, ct);
        if (pipeline is null)
        {
            pipeline = new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = response.BroadcasterId,
                Name = PipelineName,
                Description = Description,
                TriggerKind = EventTrigger,
                IsEnabled = true,
            };
            db.Pipelines.Add(pipeline);
        }

        Guid pipelineId = pipeline.Id;
        if (!await db.PipelineSteps.AnyAsync(step => step.PipelineId == pipelineId, ct))
            await BuildAsync(db, pipeline, ct);

        response.ResponseType = "pipeline";
        response.SetBindingTarget(new(BindingTargetKind.Pipeline, pipelineId.ToString()));
        response.IsEnabled = true;
        return pipeline;
    }

    private async Task BuildAsync(IApplicationDbContext db, Pipeline pipeline, CancellationToken ct)
    {
        Guid channelId = pipeline.BroadcasterId;
        string? tone = await db
            .Channels.Where(channel => channel.Id == channelId)
            .Select(channel => channel.Personality)
            .FirstOrDefaultAsync(ct);
        List<PipelineStep> steps = BuildSteps(pipeline.Id, channelId, tone);
        // GraphJsonCache is what EventResponseExecutor runs: an empty cache runs no steps at all.
        pipeline.GraphJsonCache = PipelineGraphBuilder.BuildGraphJson(steps);
        db.PipelineSteps.AddRange(steps);
    }
}
