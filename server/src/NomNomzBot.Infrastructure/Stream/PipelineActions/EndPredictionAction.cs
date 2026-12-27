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

using System.Globalization;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Infrastructure.Community;

namespace NomNomzBot.Infrastructure.Stream.PipelineActions;

/// <summary>
/// Pays out, cancels or locks the prediction this run started, else the prediction that is open now.
/// Usage: { "type": "end_prediction", "result": "resolve", "winner": "{args.1}" }
/// </summary>
public sealed class EndPredictionAction(ITwitchPredictionsApi predictions) : ICommandAction
{
    private const string Resolve = "resolve";
    private const string Cancel = "cancel";
    private const string Lock = "lock";

    public string ActionType => "end_prediction";

    public IReadOnlyList<string> OutputVariables =>
        [
            PredictionVariables.Id,
            PredictionVariables.Title,
            PredictionVariables.Status,
            PredictionVariables.Winner,
            PredictionVariables.WinnerPoints,
            PredictionVariables.WinnerUsers,
        ];

    public LocalizedText Category => new("pipeline.category.stream");

    public LocalizedText Description => new("pipeline.end_prediction.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "result",
                PipelineActionFieldKind.Enum,
                Required: true,
                Options: [Resolve, Cancel, Lock],
                Description: new("pipeline.end_prediction.result.help")
            ),
            new(
                "winner",
                PipelineActionFieldKind.Text,
                Templated: true,
                Description: new("pipeline.end_prediction.winner.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string? result = action.GetString("result");
        string? twitchStatus = result switch
        {
            Resolve => "RESOLVED",
            Cancel => "CANCELED",
            Lock => "LOCKED",
            _ => null,
        };
        if (twitchStatus is null)
            return ActionResult.Failure("Choose what to do: pay out, cancel or lock.");

        ctx.Variables.TryGetValue(PredictionVariables.Id, out string? ownId);
        Result<TwitchPage<TwitchPrediction>> found = await predictions.GetPredictionsAsync(
            ctx.BroadcasterId,
            string.IsNullOrEmpty(ownId) ? null : [ownId],
            new(PageSize: 1),
            ctx.CancellationToken
        );
        if (found.IsFailure)
            return LiveOpsStep.Failed(found, "predictions");

        TwitchPrediction? prediction = found.Value.Items.FirstOrDefault();
        string status = prediction?.Status.ToUpperInvariant() ?? string.Empty;
        if (prediction is null || status is not ("ACTIVE" or "LOCKED"))
            return ActionResult.Failure("No prediction is open, so there is nothing to end.");
        if (result == Lock && status == "LOCKED")
            return ActionResult.Failure("The prediction is already locked.");

        string? winnerId = null;
        if (result == Resolve)
        {
            string winner = action.GetString("winner")?.Trim() ?? string.Empty;
            winnerId = WinnerOf(prediction.Outcomes, winner)?.Id;
            if (winnerId is null)
                return ActionResult.Failure(UnknownWinner(prediction.Outcomes, winner));
        }

        Result<TwitchPrediction> ended = await predictions.EndPredictionAsync(
            ctx.BroadcasterId,
            prediction.Id,
            twitchStatus,
            winnerId,
            ctx.CancellationToken
        );
        if (ended.IsFailure)
            return LiveOpsStep.Failed(ended, "predictions");

        foreach ((string key, string value) in PredictionVariables.ForRun(ended.Value))
            ctx.Variables[key] = value;
        return ActionResult.Success(
            $"prediction {ended.Value.Status.ToLowerInvariant()}: {ended.Value.Title}"
        );
    }

    /// <summary>
    /// The one outcome with this name, else the one with this number. A payout cannot be undone, so anything
    /// that is not exactly one outcome gives null.
    /// </summary>
    private static TwitchPredictionOutcome? WinnerOf(
        IReadOnlyList<TwitchPredictionOutcome> outcomes,
        string winner
    )
    {
        List<TwitchPredictionOutcome> named =
        [
            .. outcomes.Where(outcome =>
                string.Equals(outcome.Title.Trim(), winner, StringComparison.OrdinalIgnoreCase)
            ),
        ];
        if (named.Count > 0)
            return named.Count == 1 ? named[0] : null;

        bool isNumber = int.TryParse(
            winner,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out int number
        );
        return isNumber && number >= 1 && number <= outcomes.Count ? outcomes[number - 1] : null;
    }

    private static string UnknownWinner(
        IReadOnlyList<TwitchPredictionOutcome> outcomes,
        string winner
    )
    {
        string choices = string.Join(
            ", ",
            outcomes.Select((outcome, index) => $"{index + 1}. {outcome.Title}")
        );
        return $"\"{winner}\" is not one of the outcomes, so nobody was paid. Use the name or the number: {choices}";
    }
}
