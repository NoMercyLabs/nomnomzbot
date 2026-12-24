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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Domain.Commands.Entities;

namespace NomNomzBot.Infrastructure.Notifications.Sources;

/// <summary>
/// PE-01 made five saved pipeline parts do what they say: a role check, a chance check, Not and a wait in a
/// pipeline without blocks, and a switch or repeat on a single-brace {name}. One item per channel names the
/// pipelines that hold one, so the owner can check them. The key carries no date, so a dismissal is permanent.
/// </summary>
public sealed class PipelineChecksFixedSource(IApplicationDbContext db, TimeProvider clock)
    : IActionRequiredSource
{
    private const string KeyPrefix = "pipeline-checks-fixed:";
    private const string WaitAction = "wait_for_event";
    private static readonly string[] SettingChecks = ["user_role", "random"];
    private static readonly string[] NameBlocks = ["switch", "loop"];

    public string SourceKey => "pipeline_checks_fixed";

    public IReadOnlyCollection<string> KeyPrefixes { get; } = [KeyPrefix];

    public IReadOnlyCollection<string> InvalidatingEventTypes { get; } = [];

    public async Task<Result<List<ActionRequiredItemDto>>> GetItemsAsync(
        Guid channelId,
        IReadOnlySet<string> dismissedKeys,
        CancellationToken cancellationToken = default
    )
    {
        string id = KeyPrefix + channelId;
        if (dismissedKeys.Contains(id))
            return Result.Success<List<ActionRequiredItemDto>>([]);

        List<Pipeline> candidates = await db
            .Pipelines.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(p =>
                p.BroadcasterId == channelId
                && p.DeletedAt == null
                && p.Steps.Any(s =>
                    s.ActionType == WaitAction
                    || NameBlocks.Contains(s.BlockKind)
                    || s.Conditions.Any(c => c.Negate || SettingChecks.Contains(c.ConditionType))
                )
            )
            .Include(p => p.Steps)
                .ThenInclude(s => s.Conditions)
            .ToListAsync(cancellationToken);

        List<string> names =
        [
            .. candidates
                .Where(HoldsAFixedPart)
                .Select(p => p.Name)
                .Order(StringComparer.OrdinalIgnoreCase),
        ];
        if (names.Count == 0)
            return Result.Success<List<ActionRequiredItemDto>>([]);

        return Result.Success<List<ActionRequiredItemDto>>([ToItem(id, names)]);
    }

    public Task<Result<List<string>>> ResolveDismissalKeysAsync(
        Guid channelId,
        string itemId,
        CancellationToken cancellationToken = default
    ) => Task.FromResult(Result.Success<List<string>>([itemId]));

    private static bool HoldsAFixedPart(Pipeline pipeline)
    {
        bool withoutBlocks = pipeline.Steps.All(s => s.BlockKind is null && s.ParentStepId is null);
        List<PipelineStepCondition> checks = [.. pipeline.Steps.SelectMany(s => s.Conditions)];

        return checks.Any(c => SettingChecks.Contains(c.ConditionType))
            || (withoutBlocks && checks.Any(c => c.Negate))
            || (withoutBlocks && pipeline.Steps.Any(s => s.ActionType == WaitAction))
            || pipeline.Steps.Any(ChoosesOnASingleBraceName);
    }

    // The same test as pe01-live-count.sql: a value that opens with "{" but not with "{{".
    private static bool ChoosesOnASingleBraceName(PipelineStep step) =>
        step.BlockKind is { } kind
        && NameBlocks.Contains(kind)
        && step.BlockConfigJson is { } config
        && config.Contains("\"{", StringComparison.Ordinal)
        && !config.Contains("\"{{", StringComparison.Ordinal);

    private ActionRequiredItemDto ToItem(string id, List<string> names) =>
        new(
            Id: id,
            Kind: "pipeline_checks_fixed",
            Severity: "info",
            TitleKey: "attention_pipeline_checks_fixed_title",
            MessageKey: "attention_pipeline_checks_fixed_message",
            Parameters: new Dictionary<string, string>
            {
                ["pipelineNames"] = string.Join(", ", names),
            },
            DetectedAt: clock.GetUtcNow().UtcDateTime,
            DeepLinkRoute: DeepLinkRoutes.Pipelines,
            SourceUserId: null,
            SourceUserName: null,
            Count: names.Count,
            QueueItemIds: []
        );
}
