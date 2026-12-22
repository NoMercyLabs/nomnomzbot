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
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Domain.Commands.ValueObjects;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>
/// Builds the <see cref="CommandOutcome"/> of one chat command run from what that run reported. A kind the run
/// does not report (points moved, for one) is left out instead of guessed.
/// </summary>
public static class CommandOutcomes
{
    private const string PlaySoundAction = "play_sound";
    private const string WidgetEventAction = "widget_event";

    public static CommandOutcome Failed(string failure) => new() { Failure = failure };

    /// <summary>A run that reports only whether it worked (a code script, a bound action or command).</summary>
    public static CommandOutcome Plain(bool succeeded) =>
        succeeded ? new() : Failed(CommandFailures.Error);

    /// <summary>A built-in run: its song request result, and the failure when it broke or its reply was lost.</summary>
    public static CommandOutcome FromBuiltin(SongRequestOutcome? songRequest, string? failure) =>
        new()
        {
            Effects = songRequest is null ? [] : [CommandEffects.SongRequest],
            SongRequest = songRequest,
            Failure = failure,
        };

    /// <summary>A pipeline run: its name, whether it answered in chat, and the sound and overlay steps that worked.</summary>
    public static CommandOutcome FromPipeline(
        PipelineExecutionResult result,
        string? pipelineName,
        bool succeeded
    )
    {
        List<string> effects = [CommandEffects.Pipeline];
        if (result.RepliedToChat)
            effects.Add(CommandEffects.ChatReply);
        if (RanStep(result, PlaySoundAction))
            effects.Add(CommandEffects.Sound);
        if (RanStep(result, WidgetEventAction))
            effects.Add(CommandEffects.Overlay);

        return new()
        {
            Effects = effects,
            PipelineName = pipelineName,
            Failure = succeeded ? null : CommandFailures.Error,
        };
    }

    /// <summary>A template reply: where it arrived, or the failure when nothing arrived where it should.</summary>
    public static CommandOutcome FromReply(ReplyOutcome outcome, bool succeeded)
    {
        List<string> effects = [];
        if (outcome.SentToChat)
            effects.Add(CommandEffects.ChatReply);
        if (outcome.SentToOverlay)
            effects.Add(CommandEffects.OverlayReply);

        return new()
        {
            Effects = effects,
            Failure = succeeded ? null : CommandFailures.ReplyNotSent,
        };
    }

    private static bool RanStep(PipelineExecutionResult result, string actionType) =>
        result.StepLogs.Any(step =>
            step.Succeeded && string.Equals(step.ActionType, actionType, StringComparison.Ordinal)
        );
}
