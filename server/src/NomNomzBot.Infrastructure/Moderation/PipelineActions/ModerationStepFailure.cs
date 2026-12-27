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

/// <summary>Turns a refused moderation call into the failure a streamer reads on the step.</summary>
internal static class ModerationStepFailure
{
    public static ActionResult From(string step, Result refused)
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
                $"{step} needs a permission re-granted — check the dashboard's connection status to re-authorize",
                refused.ErrorCode
            ),
            false => ActionResult.Failure($"{step}: {refused.ErrorMessage}", refused.ErrorCode),
        };
    }
}
