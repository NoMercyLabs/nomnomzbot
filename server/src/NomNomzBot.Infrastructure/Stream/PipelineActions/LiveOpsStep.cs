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

using System.Text.RegularExpressions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;

namespace NomNomzBot.Infrastructure.Stream.PipelineActions;

/// <summary>What the poll, prediction and marker steps share: their options and their failure text.</summary>
internal static partial class LiveOpsStep
{
    /// <summary>The filled-in options. A word the viewer did not type stays <c>{args.4}</c> and is left out.</summary>
    public static IReadOnlyList<string> Options(ActionDefinition action, string field) =>
        [
            .. action
                .GetStringList(field)
                .Select(option => option.Trim())
                .Where(option => option.Length > 0 && !UnfilledPlaceholder().IsMatch(option))
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];

    /// <summary>Why Twitch would refuse the title or the options, or null when they fit.</summary>
    public static string? TextProblem(
        string title,
        int maxTitleLength,
        IReadOnlyList<string> options,
        int maxOptions
    )
    {
        if (title.Length == 0)
            return "The title is empty. Fill in a title.";
        if (title.Length > maxTitleLength)
            return $"The title is longer than {maxTitleLength} characters. Make it shorter.";
        if (options.Count < 2 || options.Count > maxOptions)
            return $"Twitch needs 2 to {maxOptions} different options, and there are {options.Count}.";

        string? tooLong = options.FirstOrDefault(option => option.Length > MaxOptionLength);
        return tooLong switch
        {
            null => null,
            _ =>
                $"The option \"{tooLong}\" is longer than {MaxOptionLength} characters. Make it shorter.",
        };
    }

    /// <summary>
    /// The failed step. A missing permission already raised the re-grant prompt inside the Twitch client.
    /// </summary>
    public static ActionResult Failed(Result failure, string permission) =>
        failure.ErrorCode switch
        {
            TwitchErrorCodes.MissingScope => ActionResult.Failure(
                $"The bot has no permission for {permission} yet. Allow it on the dashboard, then try again."
            ),
            _ => ActionResult.Failure(
                failure.ErrorMessage ?? $"Twitch refused the {permission} request. Try again."
            ),
        };

    private const int MaxOptionLength = 25;

    [GeneratedRegex(@"^\{[\w.]+\}$", RegexOptions.None, matchTimeoutMilliseconds: 100)]
    private static partial Regex UnfilledPlaceholder();
}
