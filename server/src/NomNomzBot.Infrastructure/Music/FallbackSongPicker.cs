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

/// <summary>
/// Picks fallback songs from a pool: a shuffled pass visits every id once, an id is never repeated within the
/// last N picks (also across the pass boundary) unless the pool is too small, and the pass reshuffles when it
/// ends. The pool may change between calls; ids that left are dropped and new ids join the current pass.
/// </summary>
public sealed class FallbackSongPicker
{
    private readonly int _avoidLast;
    private readonly Random _rng;
    private readonly List<string> _pending = new();
    private readonly HashSet<string> _playedThisPass = new(StringComparer.Ordinal);
    private readonly List<string> _recent = new();

    public FallbackSongPicker(int avoidLast, Random rng)
    {
        _avoidLast = Math.Max(0, avoidLast);
        _rng = rng;
    }

    public string? Next(IReadOnlyList<string> poolIds)
    {
        List<string> pool = poolIds.Distinct(StringComparer.Ordinal).ToList();
        if (pool.Count == 0)
        {
            _pending.Clear();
            _playedThisPass.Clear();
            return null;
        }

        SyncWithPool(pool);
        int avoid = Math.Min(_avoidLast, pool.Count - 1);
        HashSet<string> recent = _recent
            .Skip(Math.Max(0, _recent.Count - avoid))
            .ToHashSet(StringComparer.Ordinal);

        int index = _pending.FindIndex(id => !recent.Contains(id));
        if (index < 0)
        {
            StartPass(pool);
            index = _pending.FindIndex(id => !recent.Contains(id));
        }

        string pick = _pending[index];
        _pending.RemoveAt(index);
        _playedThisPass.Add(pick);
        _recent.Add(pick);
        if (_recent.Count > _avoidLast)
            _recent.RemoveRange(0, _recent.Count - _avoidLast);
        return pick;
    }

    private void SyncWithPool(List<string> pool)
    {
        HashSet<string> inPool = pool.ToHashSet(StringComparer.Ordinal);
        _pending.RemoveAll(id => !inPool.Contains(id));
        _playedThisPass.RemoveWhere(id => !inPool.Contains(id));
        _recent.RemoveAll(id => !inPool.Contains(id));

        foreach (string id in pool)
        {
            if (_playedThisPass.Contains(id) || _pending.Contains(id))
                continue;
            _pending.Insert(_rng.Next(_pending.Count + 1), id);
        }

        if (_pending.Count == 0)
            StartPass(pool);
    }

    private void StartPass(List<string> pool)
    {
        _playedThisPass.Clear();
        _pending.Clear();
        _pending.AddRange(pool);
        for (int i = _pending.Count - 1; i > 0; i--)
        {
            int j = _rng.Next(i + 1);
            (_pending[i], _pending[j]) = (_pending[j], _pending[i]);
        }
    }
}
