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

using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.PickLists.Entities;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Commands.Arguments;

/// <summary>
/// Reads what a channel's commands take and keeps the answer until something it was read from changes. The key
/// of the kept answer holds the state of every command, pipeline, list and script, so an edit is seen at once.
/// </summary>
public sealed class CommandArgumentService(
    IApplicationDbContext db,
    IBuiltinCommandCatalog catalog,
    IEnumerable<ICommandAction> actions,
    IMemoryCache cache
) : ICommandArgumentService
{
    private static readonly TimeSpan KeptFor = TimeSpan.FromHours(1);

    private sealed record ScriptStamp(Guid ScriptId, Guid VersionId, string? Hash);

    private sealed record ScriptKey(Guid VersionId, string? Hash);

    private sealed record ChannelKey(Guid ChannelId, string Fingerprint);

    public async Task<
        IReadOnlyDictionary<Guid, IReadOnlyList<CommandArgument>>
    > ListForChannelAsync(Guid channelId, CancellationToken ct = default)
    {
        List<Command> commands = await db
            .Commands.AsNoTracking()
            .Where(command => command.BroadcasterId == channelId && command.IsEnabled)
            .OrderBy(command => command.Id)
            .ToListAsync(ct);
        List<ScriptStamp> scripts = await ListScriptsAsync(channelId, ct);
        ChannelKey key = new(channelId, await FingerprintAsync(channelId, commands, scripts, ct));
        if (
            cache.TryGetValue(
                key,
                out IReadOnlyDictionary<Guid, IReadOnlyList<CommandArgument>>? kept
            ) && kept is not null
        )
            return kept;

        CommandSources sources = await LoadSourcesAsync(channelId, commands, scripts, ct);
        Dictionary<string, IReadOnlyList<PipelineActionFieldDescriptor>> fields = new(
            StringComparer.OrdinalIgnoreCase
        );
        foreach (ICommandAction action in actions)
            fields[action.ActionType] = action.Fields;

        Dictionary<Guid, IReadOnlyList<CommandArgument>> read = commands.ToDictionary(
            command => command.Id,
            command => new CommandArgumentReader(sources, fields).Read(command)
        );
        return Keep<IReadOnlyDictionary<Guid, IReadOnlyList<CommandArgument>>>(key, read);
    }

    public IReadOnlyList<CommandArgument> ListForBuiltin(string builtinKey) =>
        catalog.Get(builtinKey)?.Arguments ?? [];

    private Task<List<ScriptStamp>> ListScriptsAsync(Guid channelId, CancellationToken ct) =>
        db
            .CodeScripts.Where(script => script.BroadcasterId == channelId)
            .Join(
                db.CodeScriptVersions,
                script => script.CurrentVersionId,
                version => version.Id,
                (script, version) =>
                    new
                    {
                        script.Id,
                        VersionId = version.Id,
                        version.CompiledHash,
                    }
            )
            .OrderBy(row => row.Id)
            .Select(row => new ScriptStamp(row.Id, row.VersionId, row.CompiledHash))
            .ToListAsync(ct);

    // A command's own row changes on every use, so its fields are in the key and its change date is not.
    private async Task<string> FingerprintAsync(
        Guid channelId,
        List<Command> commands,
        List<ScriptStamp> scripts,
        CancellationToken ct
    )
    {
        var pipelines = await db
            .Pipelines.Where(pipeline => pipeline.BroadcasterId == channelId && pipeline.IsEnabled)
            .OrderBy(pipeline => pipeline.Id)
            .Select(pipeline => new { pipeline.Id, pipeline.Name })
            .ToListAsync(ct);
        List<string?> graphs = await db
            .Pipelines.Where(pipeline =>
                pipeline.BroadcasterId == channelId
                && pipeline.IsEnabled
                && !db.PipelineSteps.Any(step => step.PipelineId == pipeline.Id && step.IsEnabled)
            )
            .OrderBy(pipeline => pipeline.Id)
            .Select(pipeline => pipeline.GraphJsonCache)
            .ToListAsync(ct);
        var steps = await db
            .PipelineSteps.Where(step => step.BroadcasterId == channelId && step.IsEnabled)
            .OrderBy(step => step.Id)
            .Select(step => new { step.Id, step.UpdatedAt })
            .ToListAsync(ct);
        var lists = await db
            .PickLists.Where(list => list.BroadcasterId == channelId)
            .OrderBy(list => list.Id)
            .Select(list => new { list.Id, list.UpdatedAt })
            .ToListAsync(ct);
        var bodies = commands.Select(command => new
        {
            command.Id,
            command.Name,
            command.Tier,
            command.TemplateResponse,
            command.TemplateResponses,
            command.PipelineId,
            command.CodeScriptId,
            command.TargetKind,
            command.TargetCommandId,
            command.TargetActionType,
            command.TargetActionParamsJson,
        });

        byte[] state = JsonSerializer.SerializeToUtf8Bytes(
            new
            {
                bodies,
                pipelines,
                graphs,
                steps,
                lists,
                scripts,
            }
        );
        return Convert.ToHexString(SHA256.HashData(state));
    }

    private async Task<CommandSources> LoadSourcesAsync(
        Guid channelId,
        List<Command> commands,
        List<ScriptStamp> scripts,
        CancellationToken ct
    )
    {
        List<Pipeline> pipelines = await db
            .Pipelines.AsNoTracking()
            .Where(pipeline => pipeline.BroadcasterId == channelId && pipeline.IsEnabled)
            .ToListAsync(ct);
        List<PipelineStep> steps = await db
            .PipelineSteps.AsNoTracking()
            .Include(step => step.Conditions)
            .Where(step => step.BroadcasterId == channelId && step.IsEnabled)
            .OrderBy(step => step.Order)
            .ToListAsync(ct);
        HashSet<Guid> withRows = [.. steps.Select(step => step.PipelineId)];
        foreach (Pipeline pipeline in pipelines.Where(pipeline => !withRows.Contains(pipeline.Id)))
            steps.AddRange(ReadGraph(pipeline));

        List<PickList> lists = await db
            .PickLists.AsNoTracking()
            .Where(list => list.BroadcasterId == channelId)
            .ToListAsync(ct);
        Dictionary<string, IReadOnlyList<string>> pickLists = new(StringComparer.OrdinalIgnoreCase);
        foreach (PickList list in lists)
            pickLists[list.Name] = list.Items;

        return new(
            commands.ToDictionary(command => command.Id),
            pipelines.ToDictionary(pipeline => pipeline.Id),
            steps.ToLookup(step => step.PipelineId),
            pickLists,
            await ReadScriptsAsync(scripts, ct)
        );
    }

    // The engine runs the stored graph of a pipeline without enabled rows, so its steps are read the same way.
    private static List<PipelineStep> ReadGraph(Pipeline pipeline)
    {
        if (string.IsNullOrWhiteSpace(pipeline.GraphJsonCache))
            return [];

        PipelineDefinition? definition;
        try
        {
            definition = JsonSerializer.Deserialize<PipelineDefinition>(
                pipeline.GraphJsonCache,
                JsonSerializerOptions.Web
            );
        }
        catch (JsonException)
        {
            return [];
        }

        if (definition is not { Steps.Count: > 0 })
            return [];

        List<PipelineStep> steps = PipelineDraftRows.Build(definition, pipeline.BroadcasterId);
        foreach (PipelineStep step in steps)
            step.PipelineId = pipeline.Id;

        return [.. steps.OrderBy(step => step.Order)];
    }

    // A published version never changes, so its reads are kept on their own: one edit reads one script again.
    private async Task<Dictionary<Guid, ArgumentReads>> ReadScriptsAsync(
        List<ScriptStamp> scripts,
        CancellationToken ct
    )
    {
        Dictionary<Guid, ArgumentReads> reads = [];
        foreach (ScriptStamp script in scripts)
        {
            ScriptKey key = new(script.VersionId, script.Hash);
            if (!cache.TryGetValue(key, out ArgumentReads? kept) || kept is null)
            {
                string source = await db
                    .CodeScriptVersions.Where(version => version.Id == script.VersionId)
                    .Select(version => version.CompiledJs ?? version.SourceCode)
                    .FirstAsync(ct);
                kept = Keep(key, ScriptArgumentReader.Read(source));
            }

            reads[script.ScriptId] = kept;
        }

        return reads;
    }

    private T Keep<T>(object key, T value) =>
        cache.Set(key, value, new MemoryCacheEntryOptions { SlidingExpiration = KeptFor });
}
