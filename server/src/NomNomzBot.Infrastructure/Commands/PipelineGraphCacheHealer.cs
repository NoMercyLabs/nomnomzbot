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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Infrastructure.Content.PlatformContent;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>
/// Keeps <see cref="Pipeline.GraphJsonCache"/> filled for every pipeline that has step rows. The timer
/// service and the reward handler read only that cache, so a pipeline saved with rows alone ran nothing
/// when a timer or reward fired. The graph comes from <see cref="PipelineGraphBuilder"/>, the same builder
/// the channel registry uses for chat commands.
/// </summary>
public sealed class PipelineGraphCacheHealer
{
    private readonly IApplicationDbContext _db;

    public PipelineGraphCacheHealer(IApplicationDbContext db) => _db = db;

    /// <summary>Fills the cache of every pipeline with step rows and an empty cache. Returns the count healed.</summary>
    public Task<int> HealMissingAsync(CancellationToken ct = default) =>
        HealAsync(_db.Pipelines.Where(p => p.GraphJsonCache == null || p.GraphJsonCache == ""), ct);

    /// <summary>Rebuilds the cache of the given pipelines from their step rows, for a writer that just saved rows.</summary>
    public Task<int> RebuildAsync(
        IReadOnlyCollection<Guid> pipelineIds,
        CancellationToken ct = default
    ) => HealAsync(_db.Pipelines.Where(p => pipelineIds.Contains(p.Id)), ct);

    /// <summary>
    /// Gives check rows saved before rows kept their settings (min_role, chance, ...) those settings back
    /// from the pipeline's cache, so an old mods-only or chance rule works without a new save. A row that
    /// holds settings is never touched, so a second run changes nothing. Returns the count of rows filled.
    /// </summary>
    public async Task<int> BackfillConditionSettingsAsync(CancellationToken ct = default)
    {
        List<Guid> pipelineIds = await _db
            .PipelineSteps.Where(s => s.Conditions.Any(c => c.ParametersJson == null))
            .Select(s => s.PipelineId)
            .Distinct()
            .ToListAsync(ct);
        Dictionary<Guid, string> caches = await _db
            .Pipelines.Where(p =>
                pipelineIds.Contains(p.Id) && p.GraphJsonCache != null && p.GraphJsonCache != ""
            )
            .ToDictionaryAsync(p => p.Id, p => p.GraphJsonCache ?? string.Empty, ct);
        if (caches.Count == 0)
            return 0;

        List<Guid> cachedIds = [.. caches.Keys];
        List<PipelineStep> steps = await _db
            .PipelineSteps.Where(s => cachedIds.Contains(s.PipelineId))
            .Include(s => s.Conditions)
            .ToListAsync(ct);

        int filled = steps
            .GroupBy(s => s.PipelineId)
            .Sum(pipelineSteps =>
                FillFromCache([.. pipelineSteps], CacheChecksByPath(caches[pipelineSteps.Key]))
            );
        await _db.SaveChangesAsync(ct);
        return filled;
    }

    private static int FillFromCache(
        List<PipelineStep> steps,
        Dictionary<string, ConditionDefinition> cacheChecks
    )
    {
        Dictionary<Guid, PipelineStep> byId = steps.ToDictionary(s => s.Id);
        int filled = 0;
        foreach (
            IGrouping<string, PipelineStep> samePath in steps.GroupBy(s =>
                RowPath(s, byId, steps.Count)
            )
        )
        {
            PipelineStepCondition? row = samePath.Count() switch
            {
                1 => samePath.Single().Conditions.FirstOrDefault(c => c.ParametersJson == null),
                _ => null,
            };
            if (
                row is null
                || !cacheChecks.TryGetValue(samePath.Key, out ConditionDefinition? cached)
                || cached.Type != row.ConditionType
            )
                continue;

            string? settings = PipelineConditionRows
                .ToRow(cached, row.PipelineStepId, row.BroadcasterId)
                .ParametersJson;
            if (settings is null)
                continue;
            row.ParametersJson = settings;
            filled++;
        }

        return filled;
    }

    /// <summary>The cache's checks keyed by their step's place in the tree; a place held twice is left out.</summary>
    private static Dictionary<string, ConditionDefinition> CacheChecksByPath(string cacheJson)
    {
        PipelineDefinition? definition;
        try
        {
            definition = JsonSerializer.Deserialize<PipelineDefinition>(cacheJson);
        }
        catch (JsonException)
        {
            return [];
        }

        if (definition is null)
            return [];

        List<PipelineStepDefinition> wire = definition.Steps;
        Dictionary<string, int> indexById = [];
        for (int i = 0; i < wire.Count; i++)
        {
            if (!string.IsNullOrEmpty(wire[i].Id))
                indexById[wire[i].Id ?? string.Empty] = i;
        }

        Dictionary<string, ConditionDefinition> checks = [];
        HashSet<string> seen = [];
        for (int i = 0; i < wire.Count; i++)
        {
            string path = WirePath(i, wire, indexById);
            if (!seen.Add(path))
                checks.Remove(path);
            else if (wire[i].Condition is { } condition)
                checks[path] = condition;
        }

        return checks;
    }

    private static string WirePath(
        int index,
        List<PipelineStepDefinition> wire,
        Dictionary<string, int> indexById
    )
    {
        List<string> segments = [];
        int at = index;
        for (int depth = 0; depth <= wire.Count; depth++)
        {
            PipelineStepDefinition step = wire[at];
            segments.Add(Segment(step.Branch, step.Order ?? at, step.Action.Type));
            if (
                string.IsNullOrEmpty(step.ParentStepId)
                || !indexById.TryGetValue(step.ParentStepId, out at)
            )
                break;
        }

        segments.Reverse();
        return string.Join('/', segments);
    }

    private static string RowPath(
        PipelineStep step,
        Dictionary<Guid, PipelineStep> byId,
        int maxDepth
    )
    {
        List<string> segments = [];
        PipelineStep current = step;
        for (int depth = 0; depth <= maxDepth; depth++)
        {
            segments.Add(Segment(current.Branch, current.Order, current.ActionType));
            if (
                current.ParentStepId is not Guid parentId
                || !byId.TryGetValue(parentId, out PipelineStep? parent)
            )
                break;
            current = parent;
        }

        segments.Reverse();
        return string.Join('/', segments);
    }

    private static string Segment(string? branch, int order, string actionType) =>
        $"{branch}:{order}:{actionType}";

    private async Task<int> HealAsync(IQueryable<Pipeline> candidates, CancellationToken ct)
    {
        List<Pipeline> pipelines = await candidates
            .Where(p => _db.PipelineSteps.Any(s => s.PipelineId == p.Id))
            .ToListAsync(ct);
        if (pipelines.Count == 0)
            return 0;

        List<Guid> ids = [.. pipelines.Select(p => p.Id)];
        List<PipelineStep> steps = await _db
            .PipelineSteps.Where(s => ids.Contains(s.PipelineId))
            .Include(s => s.Conditions)
            .OrderBy(s => s.Order)
            .ToListAsync(ct);
        ILookup<Guid, PipelineStep> stepsByPipeline = steps.ToLookup(s => s.PipelineId);

        foreach (Pipeline pipeline in pipelines)
        {
            string graphJson = PipelineGraphBuilder.BuildGraphJson([
                .. stepsByPipeline[pipeline.Id],
            ]);
            if (pipeline.GraphJsonCache == graphJson)
                continue;

            // The platform hash is taken from the live cache, so a row still equal to its stamp must
            // follow the new cache or it reads as customized.
            bool untouched =
                pipeline.PlatformSourceHash
                == PlatformContentHash.ComputeHash(pipeline.GraphJsonCache);
            pipeline.GraphJsonCache = graphJson;
            if (untouched)
                pipeline.PlatformSourceHash = PlatformContentHash.ComputeHash(graphJson);
        }

        await _db.SaveChangesAsync(ct);
        return pipelines.Count;
    }
}
