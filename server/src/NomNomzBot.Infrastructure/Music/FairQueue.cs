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

using NomNomzBot.Domain.Music.Interfaces;

namespace NomNomzBot.Infrastructure.Music;

/// <summary>
/// Generic fair queue implementation that ensures equitable scheduling across
/// multiple owners (e.g., per-user song request fairness).
///
/// Algorithm: Each item is assigned a rank = how many items this owner
/// already has ahead in the queue + 1. The queue is sorted by rank first,
/// then insertion order within the same rank (FIFO).
///
/// Result: If N users each enqueue 1 item, all N play before anyone's 2nd item.
/// </summary>
public sealed class FairQueue<T> : IFairQueue<T>
{
    private readonly List<QueueEntry> _queue = [];
    private readonly Lock _lock = new();
    private string? _nowPlayingKey;
    private QueueEntry? _lastLocked;

    /// <summary>The first index fair ordering may use: behind the locked entry while it is still queued.</summary>
    private int FairFloor => _lastLocked is null ? 0 : _queue.IndexOf(_lastLocked) + 1;

    public int Count
    {
        get
        {
            lock (_lock)
                return _queue.Count;
        }
    }

    public bool IsEmpty
    {
        get
        {
            lock (_lock)
                return _queue.Count == 0;
        }
    }

    /// <summary>
    /// Atomic "reject if already present, otherwise enqueue". Returns <c>false</c> (and enqueues nothing)
    /// when <paramref name="isDuplicate"/> matches an item already queued.
    /// <para>A separate "is it already there?" read followed by <see cref="Enqueue"/> is NOT enough: the
    /// gap between them is a race, and two near-simultaneous requests for the same track both pass the
    /// check and both enqueue. On the live box (2026-08-25) two API instances were briefly running and
    /// every request was processed twice, which made that race certain rather than occasional. Deciding
    /// and inserting under the SAME lock closes it for good.</para>
    /// </summary>
    public bool TryEnqueueUnique(
        string ownerKey,
        T item,
        Func<T, bool> isDuplicate,
        Func<T, bool>? isFirstOfStream = null
    )
    {
        lock (_lock)
        {
            if (_queue.Any(e => isDuplicate(e.Item)))
                return false;

            EnqueueUnderLock(ownerKey, item, isFirstOfStream);
            return true;
        }
    }

    public void Enqueue(string ownerKey, T item)
    {
        lock (_lock)
        {
            EnqueueUnderLock(ownerKey, item);
        }
    }

    /// <summary>The insertion itself. Callers MUST already hold <c>_lock</c> — shared by
    /// <see cref="Enqueue"/> and <see cref="TryEnqueueUnique"/> so the fair-ranking rule lives in exactly
    /// one place. With <paramref name="isFirstOfStream"/> the new entry (a viewer's first request of the
    /// stream) lands behind the last queued first request, so first requests keep arrival order even when an
    /// operator move left the queue non-monotonic; with none queued it takes its fair place.</summary>
    private void EnqueueUnderLock(string ownerKey, T item, Func<T, bool>? isFirstOfStream = null)
    {
        // Rank = number of items this owner already has in the queue + 1, plus one while their song plays
        int ownerCount = _queue.Count(e => e.Key == KeyOf(ownerKey));
        int rank = ownerCount + 1 + NowPlayingExtra(KeyOf(ownerKey));

        QueueEntry entry = new(ownerKey, item, rank);

        // Ranks are positional and the queue is incremental (removals and MoveToFront can leave it
        // non-monotonic), so insert before the FIRST entry with a higher rank, scanning front to back.
        // Equal ranks stay FIFO because the new entry lands after them. A locked entry is never passed.
        int insertAt = isFirstOfStream is null ? -1 : AfterLastFirstRequest(isFirstOfStream);
        if (insertAt < 0)
            insertAt = _queue.FindIndex(FairFloor, e => e.Rank > rank);
        if (insertAt < 0)
            insertAt = _queue.Count;

        _queue.Insert(insertAt, entry);
    }

    /// <summary>The index just behind the last queued first-of-stream entry, or -1 when there is none
    /// past the locked entries.</summary>
    private int AfterLastFirstRequest(Func<T, bool> isFirstOfStream)
    {
        int last = _queue.FindLastIndex(e => isFirstOfStream(e.Item));
        return last >= FairFloor ? last + 1 : -1;
    }

    public T? Dequeue()
    {
        lock (_lock)
        {
            if (_queue.Count == 0)
                return default;

            QueueEntry entry = _queue[0];
            _queue.RemoveAt(0);

            RankOwner(entry.Key);

            SettleAfterPlayedSongsLeave();

            return entry.Item;
        }
    }

    public T? Peek()
    {
        lock (_lock)
        {
            return _queue.Count == 0 ? default : _queue[0].Item;
        }
    }

    public void Clear()
    {
        lock (_lock)
            _queue.Clear();
    }

    public int RemoveByOwner(string ownerKey)
    {
        lock (_lock)
        {
            int removed = _queue.RemoveAll(e => e.Key == KeyOf(ownerKey));

            RecalculateRanks();

            return removed;
        }
    }

    public bool RemoveFirst(Func<T, bool> predicate)
    {
        lock (_lock)
        {
            int index = _queue.FindIndex(e => predicate(e.Item));
            if (index < 0)
                return false;

            QueueEntry removed = _queue[index];
            _queue.RemoveAt(index);

            RankOwner(removed.Key);

            return true;
        }
    }

    public bool RemoveAt(int position)
    {
        lock (_lock)
        {
            if (position < 0 || position >= _queue.Count)
                return false;

            QueueEntry removed = _queue[position];
            _queue.RemoveAt(position);

            RankOwner(removed.Key);

            return true;
        }
    }

    public bool MoveToFront(int position, Func<T, bool>? isPinnedHead = null)
    {
        lock (_lock)
        {
            if (position < 0 || position >= _queue.Count)
                return false;

            return MoveUnderLock(position, FirstMovableIndex(isPinnedHead));
        }
    }

    public bool MoveTo(int from, int to, Func<T, bool>? isPinnedHead = null)
    {
        lock (_lock)
        {
            if (from < 0 || from >= _queue.Count || to < 0 || to >= _queue.Count)
                return false;

            int floor = FirstMovableIndex(isPinnedHead);
            if (from < floor)
                return false;

            return MoveUnderLock(from, Math.Max(to, floor));
        }
    }

    public bool TryInsertUnique(
        string ownerKey,
        T item,
        int index,
        Func<T, bool> isDuplicate,
        Func<T, bool>? isPinnedHead = null
    )
    {
        lock (_lock)
        {
            if (_queue.Any(entry => isDuplicate(entry.Item)))
                return false;

            int insertAt = Math.Clamp(index, FirstMovableIndex(isPinnedHead), _queue.Count);
            QueueEntry inserted = new(ownerKey, item, rank: 0);
            _queue.Insert(insertAt, inserted);
            RankOwner(inserted.Key);
            return true;
        }
    }

    /// <summary>
    /// Appends in the given order, ranked by position, without fair re-ranking. Restore uses it so the
    /// persisted order, operator moves included, comes back exactly as it was saved.
    /// </summary>
    public void Append(string ownerKey, T item)
    {
        lock (_lock)
        {
            int rank =
                _queue.Count(e => e.Key == KeyOf(ownerKey)) + 1 + NowPlayingExtra(KeyOf(ownerKey));
            _queue.Add(new(ownerKey, item, rank));
        }
    }

    public void SetNowPlayingOwner(string? ownerKey)
    {
        lock (_lock)
        {
            string? key = ownerKey is null ? null : KeyOf(ownerKey);
            if (key == _nowPlayingKey)
                return;

            _nowPlayingKey = key;
            RecalculateRanks();
            // A new song started: queued songs placed under the old owner's share follow the new ranks.
            SettleAfterPlayedSongsLeave();
        }
    }

    public void LockThrough(Func<T, bool>? isLastLocked)
    {
        lock (_lock)
        {
            _lastLocked = (isLastLocked is null) switch
            {
                true => null,
                false => _queue.FirstOrDefault(e => isLastLocked(e.Item)),
            };
        }
    }

    /// <summary>A pinned head (the song already handed to the provider) stays at index 0: when it starts
    /// playing, everything up to it leaves the queue, so an entry placed ahead of it would be lost.</summary>
    private int FirstMovableIndex(Func<T, bool>? isPinnedHead) =>
        isPinnedHead is not null && _queue.Count > 0 && isPinnedHead(_queue[0].Item) ? 1 : 0;

    private bool MoveUnderLock(int from, int to)
    {
        if (from == to)
            return true;

        QueueEntry entry = _queue[from];
        _queue.RemoveAt(from);
        _queue.Insert(to, entry);
        RecalculateRanks();
        return true;
    }

    /// <summary>
    /// Returns a snapshot of the queue as (item, rank, ownerKey) tuples.
    /// </summary>
    public IReadOnlyList<(T Item, int Rank, string OwnerKey)> GetSnapshot()
    {
        lock (_lock)
        {
            return [.. _queue.Select(e => (e.Item, e.Rank, e.OwnerKey))];
        }
    }

    /// <summary>Re-derives every owner's ranks from the queue's current order — the invariant every
    /// removal has to restore (rank = that owner's 1-based position among their own remaining items).</summary>
    private void RecalculateRanks()
    {
        foreach (string key in _queue.Select(e => e.Key).Distinct().ToList())
            RankOwner(key);
    }

    /// <summary>Ranks one owner's items by position, 1-based, starting one deeper while their song plays.</summary>
    private void RankOwner(string key)
    {
        int rank = 1 + NowPlayingExtra(key);
        foreach (QueueEntry e in _queue.Where(e => e.Key == key))
            e.Rank = rank++;
    }

    /// <summary>The song playing now left the queue but still counts in its owner's share.</summary>
    private int NowPlayingExtra(string key) => key == _nowPlayingKey ? 1 : 0;

    /// <summary>
    /// A song that played counted toward its owner's rank while it sat in the queue, so that owner's later
    /// requests were placed one tier too deep. Once it leaves, those requests drop a rank but keep their
    /// old place, behind other owners' higher-rank songs. A stable sort by rank restores "everyone's Nth
    /// song comes after everyone's (N-1)th" and keeps arrival order inside a tier. Only runs when a song
    /// finishes, never on an operator move, so a deliberate bump survives.
    /// </summary>
    private void SettleAfterPlayedSongsLeave()
    {
        int floor = FairFloor;
        List<QueueEntry> sorted = [.. _queue.Skip(floor).OrderBy(e => e.Rank)];
        _queue.RemoveRange(floor, sorted.Count);
        _queue.AddRange(sorted);
    }

    private static string KeyOf(string ownerKey) => ownerKey.ToUpperInvariant();

    private sealed class QueueEntry(string ownerKey, T item, int rank)
    {
        public string OwnerKey { get; } = ownerKey;

        /// <summary>The identity fairness is counted on: one person is one owner however their name is cased.</summary>
        public string Key { get; } = KeyOf(ownerKey);
        public T Item { get; } = item;
        public int Rank { get; set; } = rank;
    }
}
