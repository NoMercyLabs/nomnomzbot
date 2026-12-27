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
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Community.Events;

namespace NomNomzBot.Infrastructure.Community;

/// <summary>The <c>prediction.*</c> values, the same from an event as from a pipeline step.</summary>
internal static class PredictionVariables
{
    public const string Id = "prediction.id";
    public const string Title = "prediction.title";
    public const string Status = "prediction.status";
    public const string Winner = "prediction.winner";
    public const string WinnerPoints = "prediction.winner.points";
    public const string WinnerUsers = "prediction.winner.users";

    /// <summary>The values of a prediction. The winner is empty while there is none, and after a cancel.</summary>
    public static Dictionary<string, string> For(
        string id,
        string title,
        string status,
        PredictionOutcome? winner
    ) =>
        new(StringComparer.OrdinalIgnoreCase)
        {
            [Id] = id,
            [Title] = title,
            [Status] = status,
            [Winner] = winner?.Title ?? string.Empty,
            [WinnerPoints] = winner?.ChannelPoints.ToString(CultureInfo.InvariantCulture) ?? "0",
            [WinnerUsers] = winner?.Users.ToString(CultureInfo.InvariantCulture) ?? "0",
        };

    /// <summary>The values the next steps of a run get after it started, locked or ended a prediction.</summary>
    public static Dictionary<string, string> ForRun(TwitchPrediction prediction)
    {
        TwitchPredictionOutcome? winner = prediction.Outcomes.FirstOrDefault(outcome =>
            outcome.Id == prediction.WinningOutcomeId
        );
        return For(
            prediction.Id,
            prediction.Title,
            prediction.Status.ToLowerInvariant(),
            winner switch
            {
                null => null,
                _ => new(winner.Id, winner.Title, winner.ChannelPoints, winner.Users, winner.Color),
            }
        );
    }
}
