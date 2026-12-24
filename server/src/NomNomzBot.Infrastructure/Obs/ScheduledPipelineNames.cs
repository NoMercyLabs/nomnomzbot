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
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Commands.ValueObjects;

namespace NomNomzBot.Infrastructure.Obs;

/// <summary>
/// The names that <c>schedule_pipeline</c> steps and actions of a channel look for. A pipeline that takes such a
/// name starts to run from there, so a rename can open a way in.
/// </summary>
internal sealed class ScheduledPipelineNames(IApplicationDbContext db)
{
    public async Task<bool> ContainsAsync(Guid channel, string name, CancellationToken ct)
    {
        List<PipelineStep> rows = await db
            .PipelineSteps.AsNoTracking()
            .Where(step => step.BroadcasterId == channel)
            .ToListAsync(ct);
        List<string?> graphs = await db
            .Pipelines.Where(pipeline => pipeline.BroadcasterId == channel)
            .Select(pipeline => pipeline.GraphJsonCache)
            .ToListAsync(ct);

        IEnumerable<ActionDefinition> steps =
        [
            .. rows.Select(SavedSteps.OfRow),
            .. graphs.SelectMany(SavedSteps.OfGraph),
            .. await OfTriggersAsync(channel, ct),
        ];
        return steps.Any(step => Schedules(step, name));
    }

    private static bool Schedules(ActionDefinition step, string name) =>
        string.Equals(step.Type, "schedule_pipeline", StringComparison.OrdinalIgnoreCase)
        && string.Equals(
            step.GetString("pipeline")?.Trim(),
            name.Trim(),
            StringComparison.OrdinalIgnoreCase
        );

    private async Task<List<ActionDefinition>> OfTriggersAsync(
        Guid channel,
        CancellationToken ct
    ) =>
        [
            .. await OfAsync(db.Commands.Where(row => row.BroadcasterId == channel), ct),
            .. await OfAsync(db.ChatTriggers.Where(row => row.BroadcasterId == channel), ct),
            .. await OfAsync(db.Timers.Where(row => row.BroadcasterId == channel), ct),
            .. await OfAsync(db.EventResponses.Where(row => row.BroadcasterId == channel), ct),
            .. await OfAsync(
                db.ScheduledPipelineTasks.Where(row => row.BroadcasterId == channel),
                ct
            ),
            .. await OfAsync(db.Rewards.Where(row => row.BroadcasterId == channel), ct),
            .. await OfAsync(db.CatalogItems.Where(row => row.BroadcasterId == channel), ct),
            .. await OfAsync(db.Giveaways.Where(row => row.BroadcasterId == channel), ct),
            .. await OfAsync(db.ChatFilters.Where(row => row.BroadcasterId == channel), ct),
            .. await OfAsync(
                db.InboundWebhookEndpoints.Where(row => row.BroadcasterId == channel),
                ct
            ),
            .. await OfAsync(db.Channels.Where(row => row.Id == channel), ct),
        ];

    private static async Task<IEnumerable<ActionDefinition>> OfAsync<TRow>(
        IQueryable<TRow> rows,
        CancellationToken ct
    )
        where TRow : class, IBindingTargetHolder
    {
        List<TRow> found = await rows.AsNoTracking()
            .Where(row => row.TargetActionType != null)
            .ToListAsync(ct);
        return found.Select(row =>
            SavedSteps.Of(row.TargetActionType!, row.TargetActionParamsJson)
        );
    }
}
