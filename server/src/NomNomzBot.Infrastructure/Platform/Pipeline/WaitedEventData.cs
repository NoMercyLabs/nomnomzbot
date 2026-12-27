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

using NomNomzBot.Infrastructure.Community;

namespace NomNomzBot.Infrastructure.Platform.Pipeline;

/// <summary>What a run parked on <c>wait_for_event</c> gets from the event, and whether the event is its own.</summary>
internal static class WaitedEventData
{
    /// <summary>Events that end something a step can start. Their values also go in under their plain name.</summary>
    private static readonly Dictionary<string, string> StartedByAStep = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["channel.poll.end"] = "poll",
        ["channel.prediction.end"] = "prediction",
    };

    /// <summary>The run variables of a matched event: every value as <c>event.*</c>.</summary>
    public static Dictionary<string, string> For(
        string eventName,
        IReadOnlyDictionary<string, string> eventData
    )
    {
        Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string key, string value) in eventData)
            values[key] = value;
        PollVariables.ClearMissingWinner(values);

        Dictionary<string, string> merged = new(StringComparer.OrdinalIgnoreCase)
        {
            ["event.name"] = eventName,
            ["event.matched"] = "true",
            ["event.timed_out"] = "false",
        };
        foreach ((string key, string value) in values)
            merged[$"event.{key}"] = value;

        if (!StartedByAStep.TryGetValue(eventName, out string? subject))
            return merged;

        foreach ((string key, string value) in values)
        {
            if (key.StartsWith($"{subject}.", StringComparison.OrdinalIgnoreCase))
                merged[key] = value;
        }
        return merged;
    }

    /// <summary>
    /// False when the run waits for the end of its own poll or prediction and the event is about another one.
    /// Twitch reports an old poll again when it is archived, and that must not end the wait for a new poll.
    /// </summary>
    public static bool IsForRun(
        string eventName,
        IReadOnlyDictionary<string, string> eventData,
        IReadOnlyDictionary<string, string> runVariables
    )
    {
        if (!StartedByAStep.TryGetValue(eventName, out string? subject))
            return true;

        string runId = runVariables.GetValueOrDefault($"{subject}.id", string.Empty);
        string eventId = eventData.GetValueOrDefault($"{subject}.id", string.Empty);
        string runStatus = runVariables.GetValueOrDefault($"{subject}.status", string.Empty);
        bool isStillOpen = runStatus.ToLowerInvariant() is "" or "active" or "locked";

        return runId.Length == 0 || !isStillOpen || runId == eventId;
    }
}
