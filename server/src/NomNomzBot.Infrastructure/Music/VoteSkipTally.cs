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

namespace NomNomzBot.Infrastructure.Music;

/// <summary>What one vote did: counted, a repeat, or the vote that reached the threshold.</summary>
public enum VoteResult
{
    Counted,
    AlreadyVoted,
    ThresholdReached,
}

/// <summary>The result of one vote with the running count and the votes needed.</summary>
public readonly record struct VoteOutcome(VoteResult Result, int Votes, int Needed);

/// <summary>
/// Counts unique viewers who vote to skip one song. A new song key starts a fresh set. The threshold
/// is reported once, on the vote that reaches it.
/// </summary>
public sealed class VoteSkipTally
{
    private readonly object _lock = new();
    private HashSet<string> _voters = new(StringComparer.OrdinalIgnoreCase);
    private string? _songKey;
    private bool _reached;

    public VoteOutcome Vote(string songKey, string userId, int threshold)
    {
        int needed = Math.Max(1, threshold);
        lock (_lock)
        {
            if (!string.Equals(_songKey, songKey, StringComparison.Ordinal))
            {
                ResetLocked();
                _songKey = songKey;
            }

            if (!_voters.Add(userId))
                return new VoteOutcome(VoteResult.AlreadyVoted, _voters.Count, needed);

            if (!_reached && _voters.Count >= needed)
            {
                _reached = true;
                return new VoteOutcome(VoteResult.ThresholdReached, _voters.Count, needed);
            }

            return new VoteOutcome(VoteResult.Counted, _voters.Count, needed);
        }
    }

    public void Reset()
    {
        lock (_lock)
            ResetLocked();
    }

    private void ResetLocked()
    {
        _voters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        _songKey = null;
        _reached = false;
    }
}
