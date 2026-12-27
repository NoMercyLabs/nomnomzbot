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

using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Infrastructure.Community;

namespace NomNomzBot.Infrastructure.Stream.PipelineActions;

/// <summary>
/// Starts a Twitch prediction. It stays open until <c>end_prediction</c> or a person picks the winner.
/// Usage: { "type": "start_prediction", "title": "Will I win?", "outcomes": ["Yes", "No"] }
/// </summary>
public sealed class StartPredictionAction(ILiveOpsService liveOps) : ICommandAction
{
    // Limits: https://dev.twitch.tv/docs/api/reference/#create-prediction
    private const int MaxTitleLength = 45;
    private const int MaxOutcomes = 10;
    private const int MinWindowSeconds = 1;
    private const int MaxWindowSeconds = 1800;
    private const int DefaultWindowSeconds = 120;

    public string ActionType => "start_prediction";

    public IReadOnlyList<string> OutputVariables =>
        [PredictionVariables.Id, PredictionVariables.Title, PredictionVariables.Status];

    public LocalizedText Category => new("pipeline.category.stream");

    public LocalizedText Description => new("pipeline.start_prediction.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "title",
                PipelineActionFieldKind.Text,
                Required: true,
                Templated: true,
                Description: new("pipeline.start_prediction.title.help")
            ),
            new(
                "outcomes",
                PipelineActionFieldKind.TextList,
                Required: true,
                Templated: true,
                Description: new("pipeline.start_prediction.outcomes.help"),
                MaxItems: MaxOutcomes
            ),
            new(
                "window_seconds",
                PipelineActionFieldKind.Number,
                Description: new("pipeline.start_prediction.window_seconds.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string title = action.GetString("title")?.Trim() ?? string.Empty;
        IReadOnlyList<string> outcomes = LiveOpsStep.Options(action, "outcomes");
        string? problem = LiveOpsStep.TextProblem(title, MaxTitleLength, outcomes, MaxOutcomes);
        if (problem is not null)
            return ActionResult.Failure(problem);

        int window = Math.Clamp(
            action.GetInt("window_seconds", DefaultWindowSeconds),
            MinWindowSeconds,
            MaxWindowSeconds
        );
        CreatePredictionRequest request = new(
            title,
            [.. outcomes.Select(outcome => new CreatePredictionOutcome(outcome))],
            window
        );

        Result<TwitchPrediction> prediction = await liveOps.CreatePredictionAsync(
            ctx.BroadcasterId,
            request,
            ctx.CancellationToken
        );
        if (prediction.IsFailure)
            return LiveOpsStep.Failed(prediction, "predictions");

        foreach ((string key, string value) in PredictionVariables.ForRun(prediction.Value))
            ctx.Variables[key] = value;
        return ActionResult.Success($"prediction started: {prediction.Value.Title}");
    }
}
