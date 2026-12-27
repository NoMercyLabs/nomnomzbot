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

using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;

namespace NomNomzBot.Infrastructure.Moderation.PipelineActions;

/// <summary>What the moderation steps share: the on or off choice and the words of a failure.</summary>
internal static class ModerationStep
{
    public const string On = "on";
    public const string Off = "off";

    public static readonly string[] States = [On, Off];

    /// <summary>The step's <c>state</c>: true for on, false for off, null for anything else.</summary>
    public static bool? ReadState(ActionDefinition action) =>
        ReadChoice(action, "state") switch
        {
            On => true,
            Off => false,
            _ => null,
        };

    /// <summary>One fixed choice of the step, in small letters; null when nothing is chosen.</summary>
    public static string? ReadChoice(ActionDefinition action, string field)
    {
        string choice = (action.GetString(field) ?? string.Empty).Trim().ToLowerInvariant();
        return choice.Length > 0 ? choice : null;
    }

    public static ActionResult Invalid(string step, string problem) =>
        ActionResult.Failure($"{step}: {problem}", "VALIDATION_FAILED");

    /// <summary>The failure of a refused call. A missing permission says where to give it again.</summary>
    public static ActionResult Failed(string step, Result refused)
    {
        // Twitch names it "missing_scope", Kick and YouTube "MISSING_SCOPE".
        bool needsPermission = string.Equals(
            refused.ErrorCode,
            TwitchErrorCodes.MissingScope,
            StringComparison.OrdinalIgnoreCase
        );
        return needsPermission switch
        {
            true => ActionResult.Failure(
                $"{step} needs a moderation permission re-granted — check the dashboard's connection status to re-authorize",
                refused.ErrorCode
            ),
            false => ActionResult.Failure($"{step}: {refused.ErrorMessage}", refused.ErrorCode),
        };
    }
}
