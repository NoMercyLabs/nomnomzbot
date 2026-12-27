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

namespace NomNomzBot.Infrastructure.Stream.PipelineActions;

/// <summary>Turns a refused Twitch call into the failure text of a pipeline step.</summary>
internal static class TwitchStepFailure
{
    /// <summary>
    /// <paramref name="what"/> says what did not happen, for example "The ad did not start". The scope check in
    /// the Twitch client already asked the dashboard for the missing permission, so the text only points there.
    /// </summary>
    public static ActionResult From(Result refused, string what)
    {
        string reason = refused.ErrorCode switch
        {
            TwitchErrorCodes.MissingScope =>
                "the bot needs a Twitch permission for this. Open the dashboard, grant the permission it asks for and try again.",
            _ => TwitchReason(refused),
        };
        return ActionResult.Failure($"{what}: {reason}", refused.ErrorCode);
    }

    private static string TwitchReason(Result refused)
    {
        string message = refused.ErrorMessage ?? "Twitch refused it without a reason.";
        return refused.ErrorDetail switch
        {
            null or "" => message,
            string detail => $"{message} ({detail})",
        };
    }
}
