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
/// The paid TTS lines of each channel and what became of them: waiting, heard or refunded. The overlay page owns
/// the real queue and reports what it plays; this list turns those reports into refunds. Singleton: one shared
/// list per channel.
/// </summary>
public sealed class TtsPaidLineLedger
{
    /// <summary>A line older than this is forgotten, so a channel without an open page does not grow the list forever.</summary>
    private static readonly TimeSpan KeepFor = TimeSpan.FromHours(24);

    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, Dictionary<int, PaidLine>> _byChannel = [];

    /// <summary>Notes a paid line. Call it before the line goes to the page, so its report always finds it.</summary>
    public void Record(Guid broadcasterId, int lineId, TtsRequestSource source, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!_byChannel.TryGetValue(broadcasterId, out Dictionary<int, PaidLine>? lines))
            {
                lines = [];
                _byChannel[broadcasterId] = lines;
            }

            foreach ((int oldLineId, PaidLine line) in lines)
                if (now - line.RecordedAt > KeepFor)
                    lines.Remove(oldLineId);
            lines[lineId] = new PaidLine(source, now);
        }
    }

    /// <summary>The line left the server. From now on a clear reaches the page after the line does.</summary>
    public void MarkSent(Guid broadcasterId, int lineId)
    {
        lock (_gate)
            if (Find(broadcasterId, lineId) is { } line)
                line.WasSent = true;
    }

    /// <summary>The page plays the line. False when it was refunded already, so it must not play.</summary>
    public bool MarkHeard(Guid broadcasterId, int lineId)
    {
        lock (_gate)
        {
            if (Find(broadcasterId, lineId) is not { } line)
                return true;
            if (line.State == PaidLineState.Refunded)
                return false;

            line.State = PaidLineState.Heard;
            return true;
        }
    }

    public bool HasWaiting(Guid broadcasterId)
    {
        lock (_gate)
            return LinesOf(broadcasterId).Values.Any(line => line.State == PaidLineState.Waiting);
    }

    /// <summary>The lines that were sent and not heard yet. A line that is still on its way to the page is left out.</summary>
    public IReadOnlyList<int> SentAndWaiting(Guid broadcasterId)
    {
        lock (_gate)
            return LinesOf(broadcasterId)
                .Where(entry => entry.Value is { WasSent: true, State: PaidLineState.Waiting })
                .Select(entry => entry.Key)
                .ToList();
    }

    /// <summary>
    /// Marks the still waiting lines among <paramref name="lineIds"/> as refunded and returns the redemptions to
    /// cancel, each one once. A redemption with a line that was heard, or that was returned before, is left out.
    /// </summary>
    public IReadOnlyList<TtsRequestSource> TakeUnheard(Guid broadcasterId, IEnumerable<int> lineIds)
    {
        lock (_gate)
        {
            HashSet<string> settledRedemptions = LinesOf(broadcasterId)
                .Values.Where(line => line.State != PaidLineState.Waiting)
                .Select(line => line.Source.RedemptionId)
                .ToHashSet();
            List<TtsRequestSource> unheard = [];
            foreach (int lineId in lineIds)
            {
                if (Find(broadcasterId, lineId) is not { State: PaidLineState.Waiting } line)
                    continue;

                line.State = PaidLineState.Refunded;
                if (settledRedemptions.Add(line.Source.RedemptionId))
                    unheard.Add(line.Source);
            }

            return unheard;
        }
    }

    private PaidLine? Find(Guid broadcasterId, int lineId) =>
        LinesOf(broadcasterId).GetValueOrDefault(lineId);

    private Dictionary<int, PaidLine> LinesOf(Guid broadcasterId) =>
        _byChannel.GetValueOrDefault(broadcasterId) ?? [];

    private enum PaidLineState
    {
        Waiting,
        Heard,
        Refunded,
    }

    private sealed class PaidLine(TtsRequestSource source, DateTimeOffset recordedAt)
    {
        public TtsRequestSource Source { get; } = source;

        public DateTimeOffset RecordedAt { get; } = recordedAt;

        public bool WasSent { get; set; }

        public PaidLineState State { get; set; }
    }
}
