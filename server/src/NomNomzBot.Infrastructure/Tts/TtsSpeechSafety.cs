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

using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Domain.Moderation.ChatSafety;

namespace NomNomzBot.Infrastructure.Tts;

/// <summary>
/// The one check every line passes before it becomes audio. Speech is heard on the stream, so it can get the
/// channel banned; no setting turns this off.
/// </summary>
internal static class TtsSpeechSafety
{
    public const string RefusalMessage =
        "The bot does not say this: it holds words that can get the channel banned.";

    public static bool Holds(string text) => BannableSpeech.IsIn(text);

    /// <summary>Segments play as one line, so they are also read as one: a slur cut over two voices is still a slur.</summary>
    public static bool Holds(TtsSpeakRequest request) =>
        Holds(request.Text)
        || (
            request.Segments is { Count: > 0 } segments
            && Holds(string.Join(' ', segments.Select(segment => segment.Text)))
        );
}
