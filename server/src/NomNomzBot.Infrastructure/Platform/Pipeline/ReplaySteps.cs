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
using NomNomzBot.Application.Commands.Services;

namespace NomNomzBot.Infrastructure.Platform.Pipeline;

/// <summary>
/// Which actions a dashboard replay runs, and how what they did is counted. A replay shows a past event again:
/// it never pays, takes, bans or changes anything a second time. An action not named here is skipped, so a new
/// action is safe until someone adds it on purpose.
/// </summary>
internal static class ReplaySteps
{
    private static readonly HashSet<string> ChatSteps = new(StringComparer.OrdinalIgnoreCase)
    {
        "send_message",
        "send_reply",
        "send_random_message",
        "announce",
    };

    /// <summary>The step output that marks a step a replay left out.</summary>
    public const string SkippedOutput = "Skipped on replay";

    private const string VoiceStep = "play_tts";

    // The favorite song of a celebration is part of the show: it costs nothing and adds no request to the viewer's
    // history (Stoney, 2026-12-27, on a replayed moderator anniversary that said the song was refused). The shoutout
    // step decides on its own (ShoutoutAction reads ctx.IsReplay): it still announces and speaks, and only skips the
    // native call that Twitch rate-limits (Stoney, 2026-12-27: "i did not get a tts").
    private static readonly HashSet<string> StageSteps = new(StringComparer.OrdinalIgnoreCase)
    {
        "song_request_favorite",
        "shoutout",
        "widget_event",
        "stage_effect",
        "play_sound",
        "stop_sound",
    };

    // Flow and read-only steps: they change nothing outside the run, and the steps above need them.
    private static readonly HashSet<string> QuietSteps = new(StringComparer.OrdinalIgnoreCase)
    {
        "set_variable",
        "pick_from_list",
        "lookup_user",
        "check_balance",
        "require_tier",
        "run_pipeline",
        "return_value",
        "wait",
        "stop",
        "break",
        "continue",
    };

    public static bool Runs(string actionType) =>
        ChatSteps.Contains(actionType)
        || StageSteps.Contains(actionType)
        || QuietSteps.Contains(actionType)
        || string.Equals(actionType, VoiceStep, StringComparison.OrdinalIgnoreCase);

    public static EventResponseOutcome Tally(PipelineExecutionResult result) =>
        result
            .StepLogs.Where(step => step.Succeeded)
            .Aggregate(
                EventResponseOutcome.None,
                (total, step) =>
                    total.Plus(
                        step.Output switch
                        {
                            SkippedOutput => EventResponseOutcome.None with { StepsSkipped = 1 },
                            _ => Tally(step.ActionType),
                        }
                    )
            );

    /// <summary>What one action that ran put in front of viewers; nothing for a quiet or skipped one.</summary>
    public static EventResponseOutcome Tally(string actionType)
    {
        if (ChatSteps.Contains(actionType))
            return new(1, 0, 0);
        if (string.Equals(actionType, VoiceStep, StringComparison.OrdinalIgnoreCase))
            return new(0, 1, 0);

        return StageSteps.Contains(actionType) switch
        {
            true => new(0, 0, 1),
            false => EventResponseOutcome.None,
        };
    }
}
