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

namespace NomNomzBot.Application.Contracts.Tts;

/// <summary>The commands the TTS page accepts for its speech queue, as the wire text.</summary>
public static class TtsPlaybackCommands
{
    public const string Pause = "pause";
    public const string Resume = "resume";
    public const string Skip = "skip";
    public const string Clear = "clear";

    public static readonly IReadOnlyList<string> All = [Pause, Resume, Skip, Clear];
}
