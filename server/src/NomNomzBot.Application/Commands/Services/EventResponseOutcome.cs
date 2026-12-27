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

namespace NomNomzBot.Application.Commands.Services;

/// <summary>
/// What one configured event response actually put in front of viewers: chat lines the bot sent, TTS
/// utterances a pipeline queued, and overlay-type responses pushed. Zero is a truthful outcome — a disabled
/// response, an empty template or a failed send all count nothing.
/// </summary>
public sealed record EventResponseOutcome(int ChatMessagesSent, int TtsQueued, int OverlaysShown)
{
    public static EventResponseOutcome None { get; } = new(0, 0, 0);

    /// <summary>The command or action the response ran directly; null when it ran none.</summary>
    public EventResponseBoundRun? BoundRun { get; init; }

    /// <summary>Steps a replay left out because they change something; zero on a live run or a test.</summary>
    public int StepsSkipped { get; init; }

    public EventResponseOutcome Plus(EventResponseOutcome other) =>
        new(
            ChatMessagesSent + other.ChatMessagesSent,
            TtsQueued + other.TtsQueued,
            OverlaysShown + other.OverlaysShown
        )
        {
            BoundRun = BoundRun ?? other.BoundRun,
            StepsSkipped = StepsSkipped + other.StepsSkipped,
        };
}

/// <summary>One run of a bound command or action: what ran, and why it failed when it did.</summary>
public sealed record EventResponseBoundRun(string Ran, bool Succeeded, string? Error);
