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

using System.Collections.Concurrent;
using NomNomzBot.Domain.Moderation.ChatSafety;
using NomNomzBot.Domain.Moderation.SpamDefense;

namespace NomNomzBot.Infrastructure.Platform.Security;

/// <summary>
/// Catches a slur sent in pieces, one short line after the other. It keeps the last short lines per chat room
/// for a minute, in memory. A longer line ends the row.
/// </summary>
public sealed class SplitSpeechMemory(TimeProvider clock)
{
    private const int ShortLine = 8;
    private const int MaxLines = 16;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<string, List<Line>> _rooms = new();

    /// <summary>True when this line finishes a slur the lines before it started. Such a line is not kept.</summary>
    public bool Completes(string room, string text)
    {
        string piece = MessageNormalizer.ReadableForm(text).Trim();
        List<Line> lines = _rooms.GetOrAdd(room, _ => []);
        lock (lines)
        {
            DateTimeOffset now = clock.GetUtcNow();
            lines.RemoveAll(line => now - line.SentAt > Window);
            if (piece.Length > ShortLine)
            {
                lines.Clear();
                return false;
            }

            if (
                BannableSpeech.IsIn(string.Join(' ', lines.Select(line => line.Text).Append(piece)))
            )
                return true;

            lines.Add(new(piece, now));
            if (lines.Count > MaxLines)
                lines.RemoveAt(0);
            return false;
        }
    }

    private sealed record Line(string Text, DateTimeOffset SentAt);
}
