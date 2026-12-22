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

namespace NomNomzBot.Infrastructure.Moderation.MassBan;

/// <summary>
/// Holds the chat notices of one mass-ban sweep to Twitch's bot limit of 20 messages per 30 seconds, so a raid
/// that reaches 200 channels does not send 200 notices at once. One pacer serves one sweep.
/// </summary>
internal sealed class MassBanNoticePacer(TimeProvider clock)
{
    private const int MaxNotices = 20;
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(30);

    private readonly Queue<DateTimeOffset> _sentAt = new();

    /// <summary>Returns when one more notice may go out, and counts it as sent.</summary>
    public async Task WaitForTurnAsync(CancellationToken ct)
    {
        while (true)
        {
            DateTimeOffset now = clock.GetUtcNow();
            while (_sentAt.Count > 0 && now - _sentAt.Peek() >= Window)
                _sentAt.Dequeue();

            if (_sentAt.Count < MaxNotices)
            {
                _sentAt.Enqueue(now);
                return;
            }

            await Task.Delay(_sentAt.Peek() + Window - now, clock, ct);
        }
    }
}
