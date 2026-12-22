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

namespace NomNomzBot.Infrastructure.Tts;

/// <summary>
/// The paid TTS lines of each channel that were sent to the overlay and may still wait in its queue, with the time
/// each one is expected to start. The overlay audio page owns the real queue; this is the server's own list, so a
/// cleared queue can refund the lines that never played. Singleton: one shared list per channel.
/// </summary>
public sealed class TtsPaidLineLedger
{
    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, List<WaitingLine>> _byChannel = [];

    public void Record(
        Guid broadcasterId,
        TtsRequestSource source,
        DateTimeOffset startsAt,
        DateTimeOffset now
    )
    {
        lock (_gate)
        {
            if (!_byChannel.TryGetValue(broadcasterId, out List<WaitingLine>? lines))
            {
                lines = [];
                _byChannel[broadcasterId] = lines;
            }

            lines.RemoveAll(line => line.StartsAt <= now);
            lines.Add(new(source, startsAt));
        }
    }

    /// <summary>
    /// Empties the channel's list and returns the lines that had not started at <paramref name="now"/>; a line
    /// that started has played (or is playing) and is dropped without a refund.
    /// </summary>
    public IReadOnlyList<TtsRequestSource> TakeNotStarted(Guid broadcasterId, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!_byChannel.Remove(broadcasterId, out List<WaitingLine>? lines))
                return [];

            return lines.Where(line => line.StartsAt > now).Select(line => line.Source).ToList();
        }
    }

    private sealed record WaitingLine(TtsRequestSource Source, DateTimeOffset StartsAt);
}
