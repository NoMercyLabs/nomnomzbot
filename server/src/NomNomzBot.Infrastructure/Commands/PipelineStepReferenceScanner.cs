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
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>
/// Reads the tenant's stored <c>PipelineStep.ConfigJson</c> blobs to count the steps that name a resource
/// which has no foreign key (sound clips, widgets). The scan is done in memory because the config is an
/// opaque JSON string in both supported providers — a JSON operator would be provider-specific and would
/// still not cover the template case. The query is tenant-scoped and projects only the four columns it reads.
/// </summary>
public sealed class PipelineStepReferenceScanner : IPipelineStepReferenceScanner
{
    private const int MaxSampleNames = 5;

    /// <summary>The action type whose references live in user code, not in config — never statically visible.</summary>
    private const string RunCodeActionType = "run_code";

    private readonly IApplicationDbContext _db;

    public PipelineStepReferenceScanner(IApplicationDbContext db)
    {
        _db = db;
    }

    private sealed record StepConfigRow(Guid PipelineId, string ActionType, string? ConfigJson);

    public async Task<Result<PipelineStepReferenceScan>> ScanAsync(
        Guid broadcasterId,
        IReadOnlyList<string> fieldNames,
        IReadOnlyList<string> tokens,
        ReferenceMatchMode matchMode = ReferenceMatchMode.Exact,
        CancellationToken ct = default
    )
    {
        if (fieldNames.Count == 0 && matchMode is not ReferenceMatchMode.ContainsAnyField)
            return Result<PipelineStepReferenceScan>.Failure(
                "A reference scan needs at least one config field to read.",
                "VALIDATION_FAILED"
            );

        List<string> wanted = [.. tokens.Where(token => !string.IsNullOrWhiteSpace(token))];
        if (wanted.Count == 0)
            return Result<PipelineStepReferenceScan>.Failure(
                "A reference scan needs at least one non-empty token.",
                "VALIDATION_FAILED"
            );

        if (matchMode is ReferenceMatchMode.ContainsAnyField)
            return await ScanStepTextAsync(broadcasterId, text => ReadAsset(text, wanted), ct);

        return await ScanStepsAsync(
            broadcasterId,
            configJson => ReadFields(configJson, fieldNames, wanted, matchMode),
            ct
        );
    }

    public Task<Result<PipelineStepReferenceScan>> ScanStepTextAsync(
        Guid broadcasterId,
        Func<string, TextReference> read,
        CancellationToken ct = default
    ) => ScanStepsAsync(broadcasterId, configJson => ReadAllTexts(configJson, read), ct);

    private async Task<Result<PipelineStepReferenceScan>> ScanStepsAsync(
        Guid broadcasterId,
        Func<string?, FieldReadout> readConfig,
        CancellationToken ct
    )
    {
        List<StepConfigRow> steps = await _db
            .PipelineSteps.Where(step => step.BroadcasterId == broadcasterId)
            .Select(step => new StepConfigRow(step.PipelineId, step.ActionType, step.ConfigJson))
            .ToListAsync(ct);

        // A run_code step reaches sound clips and widgets through the scripting SDK at run time; nothing about
        // that reference is stored in config, so its presence alone makes any total a floor.
        bool unreadable = steps.Any(step =>
            string.Equals(step.ActionType, RunCodeActionType, StringComparison.OrdinalIgnoreCase)
        );

        int matchCount = 0;
        HashSet<Guid> matchedPipelineIds = [];

        foreach (StepConfigRow step in steps)
        {
            FieldReadout readout = readConfig(step.ConfigJson);
            if (readout.HasUnresolvableValue)
                unreadable = true;
            if (!readout.Matched)
                continue;

            matchCount++;
            matchedPipelineIds.Add(step.PipelineId);
        }

        List<string> pipelineNames = await PipelineNamesAsync(
            broadcasterId,
            matchedPipelineIds,
            ct
        );

        return Result<PipelineStepReferenceScan>.Success(
            new PipelineStepReferenceScan(matchCount, pipelineNames, unreadable)
        );
    }

    public async Task<Result<DirectActionScan>> ScanDirectActionsAsync(
        Guid broadcasterId,
        string actionType,
        IReadOnlyList<string> fieldNames,
        IReadOnlyList<string> tokens,
        CancellationToken ct = default
    )
    {
        List<string> wanted = [.. tokens.Where(token => !string.IsNullOrWhiteSpace(token))];
        if (wanted.Count == 0 || fieldNames.Count == 0)
            return Result<DirectActionScan>.Failure(
                "A reference scan needs a config field and a non-empty token.",
                "VALIDATION_FAILED"
            );

        List<DirectRow> rows =
        [
            .. await DirectAsync(
                _db.Commands.Where(row => row.BroadcasterId == broadcasterId),
                actionType,
                row => new BindingUsage(BindingSurfaces.Command, row.Id.ToString(), row.Name),
                ct
            ),
            .. await DirectAsync(
                _db.ChatTriggers.Where(row => row.BroadcasterId == broadcasterId),
                actionType,
                row => new BindingUsage(
                    BindingSurfaces.ChatTrigger,
                    row.Id.ToString(),
                    row.Pattern
                ),
                ct
            ),
            .. await DirectAsync(
                _db.EventResponses.Where(row => row.BroadcasterId == broadcasterId),
                actionType,
                row => new BindingUsage(
                    BindingSurfaces.EventResponse,
                    row.Id.ToString(),
                    row.EventType
                ),
                ct
            ),
            // A fired or cancelled task never runs again, so only a pending one still uses the resource.
            .. await DirectAsync(
                _db.ScheduledPipelineTasks.Where(row =>
                    row.BroadcasterId == broadcasterId
                    && row.Status == ScheduledPipelineTaskStatus.Pending
                ),
                actionType,
                row => new BindingUsage(
                    BindingSurfaces.ScheduledTask,
                    row.Id.ToString(),
                    $"Scheduled task due {row.DueAt:u}"
                ),
                ct
            ),
            .. await DirectAsync(
                _db.Timers.Where(row => row.BroadcasterId == broadcasterId),
                actionType,
                row => new BindingUsage(BindingSurfaces.Timer, row.Id.ToString(), row.Name),
                ct
            ),
            .. await DirectAsync(
                _db.Rewards.Where(row => row.BroadcasterId == broadcasterId),
                actionType,
                row => new BindingUsage(BindingSurfaces.Reward, row.Id.ToString(), row.Title),
                ct
            ),
            .. await DirectAsync(
                _db.CatalogItems.Where(row => row.BroadcasterId == broadcasterId),
                actionType,
                row => new BindingUsage(BindingSurfaces.CatalogItem, row.Id.ToString(), row.Name),
                ct
            ),
            .. await DirectAsync(
                _db.Giveaways.Where(row => row.BroadcasterId == broadcasterId),
                actionType,
                row => new BindingUsage(BindingSurfaces.Giveaway, row.Id.ToString(), row.Title),
                ct
            ),
            .. await DirectAsync(
                _db.ChatFilters.Where(row => row.BroadcasterId == broadcasterId),
                actionType,
                row => new BindingUsage(BindingSurfaces.ChatFilter, row.Id.ToString(), row.Name),
                ct
            ),
            .. await DirectAsync(
                _db.InboundWebhookEndpoints.Where(row => row.BroadcasterId == broadcasterId),
                actionType,
                row => new BindingUsage(BindingSurfaces.Webhook, row.Id.ToString(), row.Name),
                ct
            ),
            .. await DirectAsync(
                _db.Channels.Where(row => row.Id == broadcasterId),
                actionType,
                row => new BindingUsage(BindingSurfaces.Channel, row.Id.ToString(), row.Name),
                ct
            ),
        ];

        List<BindingUsage> usages = [];
        bool unreadable = false;
        foreach (DirectRow row in rows)
        {
            FieldReadout readout = ReadFields(
                row.ParamsJson,
                fieldNames,
                wanted,
                ReferenceMatchMode.Exact
            );
            if (readout.HasUnresolvableValue)
                unreadable = true;
            if (readout.Matched)
                usages.Add(row.Usage);
        }

        return Result<DirectActionScan>.Success(new DirectActionScan(usages, unreadable));
    }

    private sealed record DirectRow(BindingUsage Usage, string? ParamsJson);

    private static async Task<IEnumerable<DirectRow>> DirectAsync<TRow>(
        IQueryable<TRow> rows,
        string actionType,
        Func<TRow, BindingUsage> usage,
        CancellationToken ct
    )
        where TRow : class, IBindingTargetHolder
    {
        List<TRow> found = await rows.AsNoTracking()
            .Where(row =>
                row.TargetKind == BindingTargetKind.Action && row.TargetActionType == actionType
            )
            .ToListAsync(ct);
        return found.Select(row => new DirectRow(usage(row), row.TargetActionParamsJson));
    }

    public async Task<Result<PipelineStepReferenceScan>> CountByActionTypesAsync(
        Guid broadcasterId,
        IReadOnlyList<string> actionTypes,
        CancellationToken ct = default
    )
    {
        if (actionTypes.Count == 0)
            return Result<PipelineStepReferenceScan>.Failure(
                "An action-type count needs at least one action type.",
                "VALIDATION_FAILED"
            );

        List<StepConfigRow> steps = await _db
            .PipelineSteps.Where(step => step.BroadcasterId == broadcasterId)
            .Select(step => new StepConfigRow(step.PipelineId, step.ActionType, step.ConfigJson))
            .ToListAsync(ct);

        HashSet<string> wanted = new(actionTypes, StringComparer.OrdinalIgnoreCase);
        List<StepConfigRow> matched = [.. steps.Where(step => wanted.Contains(step.ActionType))];

        // A code script can call the provider through the SDK; that call is invisible here, so any total the
        // tenant holds code scripts for is a floor rather than a complete answer.
        bool unreadable = steps.Any(step =>
            string.Equals(step.ActionType, RunCodeActionType, StringComparison.OrdinalIgnoreCase)
        );

        HashSet<Guid> pipelineIds = [.. matched.Select(step => step.PipelineId)];
        List<string> pipelineNames = await PipelineNamesAsync(broadcasterId, pipelineIds, ct);

        return Result<PipelineStepReferenceScan>.Success(
            new PipelineStepReferenceScan(matched.Count, pipelineNames, unreadable)
        );
    }

    public async Task<Result<CommandReplyReferenceScan>> ScanCommandRepliesAsync(
        Guid broadcasterId,
        Func<string, TextReference> read,
        CancellationToken ct = default
    )
    {
        List<Command> commands = await _db
            .Commands.AsNoTracking()
            .Where(command => command.BroadcasterId == broadcasterId)
            .ToListAsync(ct);

        List<string> matchedNames = [];
        bool unknown = false;

        foreach (Command command in commands)
        {
            List<TextReference> readouts = [.. ReplyTexts(command).Select(read)];
            unknown = unknown || readouts.Any(readout => readout.Unknown);
            if (readouts.Any(readout => readout.Uses))
                matchedNames.Add(command.Name);
        }

        matchedNames.Sort(StringComparer.OrdinalIgnoreCase);

        return Result<CommandReplyReferenceScan>.Success(
            new CommandReplyReferenceScan(
                matchedNames.Count,
                [.. matchedNames.Take(MaxSampleNames)],
                unknown
            )
        );
    }

    private static IEnumerable<string> ReplyTexts(Command command)
    {
        if (!string.IsNullOrWhiteSpace(command.TemplateResponse))
            yield return command.TemplateResponse;

        foreach (string reply in command.TemplateResponses ?? [])
            if (!string.IsNullOrWhiteSpace(reply))
                yield return reply;
    }

    private async Task<List<string>> PipelineNamesAsync(
        Guid broadcasterId,
        HashSet<Guid> pipelineIds,
        CancellationToken ct
    ) =>
        (pipelineIds.Count == 0) switch
        {
            true => [],
            false => await _db
                .Pipelines.Where(pipeline =>
                    pipeline.BroadcasterId == broadcasterId && pipelineIds.Contains(pipeline.Id)
                )
                .OrderBy(pipeline => pipeline.Name)
                .Select(pipeline => pipeline.Name)
                .Take(MaxSampleNames)
                .ToListAsync(ct),
        };

    private readonly record struct FieldReadout(bool Matched, bool HasUnresolvableValue);

    /// <summary>The config's root object; false when the text is not one, so nothing in it can be told.</summary>
    private static bool TryReadRoot(string configJson, out JsonElement root)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(configJson);
            root = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            root = default;
            return false;
        }

        return root.ValueKind is JsonValueKind.Object;
    }

    private static IEnumerable<string> Texts(JsonElement element) =>
        element.ValueKind switch
        {
            JsonValueKind.String => [element.GetString() ?? string.Empty],
            JsonValueKind.Object => element
                .EnumerateObject()
                .SelectMany(property => Texts(property.Value)),
            JsonValueKind.Array => element.EnumerateArray().SelectMany(Texts),
            _ => [],
        };

    private static FieldReadout ReadAllTexts(string? configJson, Func<string, TextReference> read)
    {
        if (string.IsNullOrWhiteSpace(configJson))
            return new FieldReadout(false, false);

        // Config we cannot read might name the resource; saying "no" here would understate the radius.
        if (!TryReadRoot(configJson, out JsonElement root))
            return new FieldReadout(false, true);

        List<TextReference> readouts = [.. Texts(root).Select(read)];

        return new FieldReadout(
            readouts.Any(readout => readout.Uses),
            readouts.Any(readout => readout.Unknown)
        );
    }

    private static TextReference ReadAsset(string text, IReadOnlyList<string> wanted) =>
        new(
            Matches(text.Trim(), wanted, ReferenceMatchMode.Contains),
            text.Contains("{{", StringComparison.Ordinal)
        );

    private static FieldReadout ReadFields(
        string? configJson,
        IReadOnlyList<string> fieldNames,
        IReadOnlyList<string> wanted,
        ReferenceMatchMode matchMode
    )
    {
        if (string.IsNullOrWhiteSpace(configJson))
            return new FieldReadout(false, false);

        // Config we cannot read might name the resource; saying "no" here would understate the radius.
        if (!TryReadRoot(configJson, out JsonElement root))
            return new FieldReadout(false, true);

        bool matched = false;
        bool unresolvable = false;

        foreach (string fieldName in fieldNames)
        {
            if (!root.TryGetProperty(fieldName, out JsonElement value))
                continue;
            if (value.ValueKind is not JsonValueKind.String)
            {
                unresolvable = true;
                continue;
            }

            string? raw = value.GetString();
            if (string.IsNullOrWhiteSpace(raw))
                continue;

            // A template placeholder is resolved from the event at run time; which resource it lands on is
            // genuinely unknown until then, so it counts as unseen rather than as a miss.
            if (raw.Contains("{{", StringComparison.Ordinal))
            {
                unresolvable = true;
                continue;
            }

            if (Matches(raw.Trim(), wanted, matchMode))
                matched = true;
        }

        return new FieldReadout(matched, unresolvable);
    }

    private static bool Matches(
        string value,
        IReadOnlyList<string> wanted,
        ReferenceMatchMode matchMode
    ) =>
        matchMode switch
        {
            ReferenceMatchMode.Contains => wanted.Any(token =>
                value.Contains(token, StringComparison.OrdinalIgnoreCase)
            ),
            _ => wanted.Any(token =>
                string.Equals(value, token, StringComparison.OrdinalIgnoreCase)
            ),
        };
}
