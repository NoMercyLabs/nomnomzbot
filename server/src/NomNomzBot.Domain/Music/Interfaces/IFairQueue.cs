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

namespace NomNomzBot.Domain.Music.Interfaces;

/// <summary>
/// Generic fair queue interface that ensures equitable processing across
/// multiple sources (e.g., per-user song request fairness).
/// </summary>
public interface IFairQueue<T>
{
    /// <summary>Enqueues an item with an associated owner key for fairness.</summary>
    void Enqueue(string ownerKey, T item);

    /// <summary>
    /// Atomically rejects a duplicate or enqueues. Returns <c>false</c> and enqueues NOTHING when
    /// <paramref name="isDuplicate"/> matches an already-queued item. Checking first and calling
    /// <see cref="Enqueue"/> after is a race: two simultaneous requests for the same item both pass the
    /// check and both insert. Deciding and inserting under one lock is what makes the queue linear.
    /// <para>When <paramref name="isFirstOfStream"/> is given, the new item is a viewer's first request of
    /// the stream and is placed behind the last queued item that matches it.</para>
    /// </summary>
    bool TryEnqueueUnique(
        string ownerKey,
        T item,
        Func<T, bool> isDuplicate,
        Func<T, bool>? isFirstOfStream = null
    );

    /// <summary>Dequeues the next item using fair scheduling across owners.</summary>
    T? Dequeue();

    /// <summary>Peeks at the next item without removing it.</summary>
    T? Peek();

    /// <summary>Gets the total number of items in the queue.</summary>
    int Count { get; }

    /// <summary>Checks if the queue is empty.</summary>
    bool IsEmpty { get; }

    /// <summary>Removes all items from the queue.</summary>
    void Clear();

    /// <summary>Removes all items belonging to a specific owner.</summary>
    int RemoveByOwner(string ownerKey);

    /// <summary>Removes the first item matching <paramref name="predicate"/>. Returns false when none match.</summary>
    bool RemoveFirst(Func<T, bool> predicate);

    /// <summary>Removes the item at the specified zero-based position. Returns false if position is out of range.</summary>
    bool RemoveAt(int position);

    /// <summary>
    /// Moves the item at <paramref name="position"/> to the front of the queue — a moderator's
    /// "play this one next" override, outside the fair-scheduler's normal rank ordering. Every
    /// owner's rank is recalculated afterward so the invariant (rank = that owner's 1-based position
    /// among their own remaining items) still holds. Returns false when the position is out of range;
    /// a no-op promote of the item already at position 0 returns true. When
    /// <paramref name="isPinnedHead"/> matches the head, the item lands at index 1, behind it.
    /// </summary>
    bool MoveToFront(int position, Func<T, bool>? isPinnedHead = null);

    /// <summary>
    /// Places the item at <paramref name="from"/> exactly at index <paramref name="to"/> (the index it
    /// has after the move) — a moderator's drag-and-drop. Ranks are re-derived from the new order, so
    /// the fair-ranking rule for later enqueues is unchanged. Returns false when either index is out
    /// of range; moving an item onto its own index returns true and changes nothing. When
    /// <paramref name="isPinnedHead"/> matches the head, the head cannot move (false) and a target of
    /// index 0 lands at index 1.
    /// </summary>
    bool MoveTo(int from, int to, Func<T, bool>? isPinnedHead = null);

    /// <summary>
    /// Puts an item back exactly at <paramref name="index"/>, or last when the queue became shorter — the
    /// undo of a removal. Returns false and inserts nothing when <paramref name="isDuplicate"/> matches a
    /// queued item. When <paramref name="isPinnedHead"/> matches the head, index 0 lands at index 1.
    /// </summary>
    bool TryInsertUnique(
        string ownerKey,
        T item,
        int index,
        Func<T, bool> isDuplicate,
        Func<T, bool>? isPinnedHead = null
    );

    /// <summary>
    /// Names the owner whose song is playing right now (null when none). That song already left the
    /// queue, but it still counts in its owner's share: while it plays, the owner's next request ranks
    /// one deeper, so nobody gets a back-to-back play. Setting a different owner, or null, takes the
    /// extra rank away and re-ranks the previous owner's queued items. The queue is not re-sorted.
    /// </summary>
    void SetNowPlayingOwner(string? ownerKey);

    /// <summary>
    /// Locks the items from the head through the first one that matches: later enqueues and fair re-sorts
    /// stay behind it. Null, or no match, removes the lock, and the lock ends when that item leaves the
    /// queue. Operator moves ignore it.
    /// </summary>
    void LockThrough(Func<T, bool>? isLastLocked);

    /// <summary>Returns a snapshot of all items in fair-schedule order.</summary>
    IReadOnlyList<(T Item, int Rank, string OwnerKey)> GetSnapshot();
}
