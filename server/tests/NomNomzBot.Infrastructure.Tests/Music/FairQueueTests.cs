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

using FluentAssertions;
using NomNomzBot.Infrastructure.Music;

namespace NomNomzBot.Infrastructure.Tests.Music;

public class FairQueueTests
{
    // ─── Basic enqueue / dequeue ─────────────────────────────────────────────

    [Fact]
    public void Dequeue_SingleItem_ReturnsItem()
    {
        FairQueue<string> q = new();
        q.Enqueue("alice", "track-a");

        q.Dequeue().Should().Be("track-a");
        q.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void Dequeue_Empty_ReturnsDefault()
    {
        FairQueue<string> q = new();
        q.Dequeue().Should().BeNull();
    }

    [Fact]
    public void Count_ReflectsQueuedItems()
    {
        FairQueue<string> q = new();
        q.Enqueue("alice", "a");
        q.Enqueue("alice", "b");
        q.Enqueue("bob", "c");

        q.Count.Should().Be(3);
    }

    // ─── Fairness algorithm ──────────────────────────────────────────────────

    [Fact]
    public void Enqueue_TwoOwners_InterleavesBeforeRepeat()
    {
        FairQueue<string> q = new();
        // alice adds 2, bob adds 1
        q.Enqueue("alice", "a1");
        q.Enqueue("alice", "a2");
        q.Enqueue("bob", "b1");

        // Expected order: a1, b1, a2  (rank 1 items first, then rank 2)
        q.Dequeue().Should().Be("a1");
        q.Dequeue().Should().Be("b1");
        q.Dequeue().Should().Be("a2");
    }

    [Fact]
    public void Enqueue_ThreeOwners_RoundRobinOrdering()
    {
        FairQueue<string> q = new();
        // Each user enqueues 2 songs
        q.Enqueue("alice", "a1");
        q.Enqueue("alice", "a2");
        q.Enqueue("bob", "b1");
        q.Enqueue("bob", "b2");
        q.Enqueue("carol", "c1");
        q.Enqueue("carol", "c2");

        // Round 1: all rank-1 items (a1, b1, c1) come before round 2 (a2, b2, c2)
        List<string?> dequeued = [.. Enumerable.Range(0, 6).Select(_ => q.Dequeue())];

        dequeued.Should().BeEquivalentTo(["a1", "a2", "b1", "b2", "c1", "c2"]);

        // The first three should be the round-1 items, in insertion order
        dequeued[..3]
            .Should()
            .BeEquivalentTo(
                ["a1", "b1", "c1"],
                "rank-1 items from all owners come before rank-2 items"
            );
        dequeued[3..]
            .Should()
            .BeEquivalentTo(["a2", "b2", "c2"], "rank-2 items follow after all rank-1 items");
    }

    [Fact]
    public void Enqueue_SingleOwner_FifoOrder()
    {
        FairQueue<string> q = new();
        q.Enqueue("alice", "1");
        q.Enqueue("alice", "2");
        q.Enqueue("alice", "3");

        q.Dequeue().Should().Be("1");
        q.Dequeue().Should().Be("2");
        q.Dequeue().Should().Be("3");
    }

    // ─── Dequeue recalculation ───────────────────────────────────────────────

    [Fact]
    public void Dequeue_AfterDequeuingFirstItem_RanksRecalculated()
    {
        FairQueue<string> q = new();
        q.Enqueue("alice", "a1");
        q.Enqueue("alice", "a2");
        q.Enqueue("alice", "a3");

        q.Dequeue(); // removes a1, a2 becomes rank 1, a3 becomes rank 2

        // Now add a new item — should go after a2 (same rank 1 → end of rank-1 group)
        q.Enqueue("alice", "a4");

        // remaining: a2 (rank 1), a3 (rank 2) → a4 was added as rank 2 (alice already has a3)
        // so order: a2, a3, a4
        q.Dequeue().Should().Be("a2");
    }

    [Fact]
    public void Enqueue_FreshRank1_AfterMiddleRemoval_GoesBeforeFirstHigherRank()
    {
        FairQueue<string> q = new();
        q.Enqueue("alice", "a1");
        q.Enqueue("bob", "b1");
        q.Enqueue("alice", "a2");
        q.Enqueue("bob", "b2");
        q.Enqueue("alice", "a3");
        // queue: a1 b1 a2 b2 a3. Removing b1 leaves b2 as rank 1 behind a2 (rank 2): a1 a2 b2 a3.
        q.RemoveFirst(item => item == "b1");

        q.Enqueue("carol", "c1");

        List<string> order = [.. q.GetSnapshot().Select(e => e.Item)];
        order.Should().Equal("a1", "c1", "a2", "b2", "a3");
        q.GetSnapshot().Single(e => e.Item == "c1").Rank.Should().Be(1);
    }

    [Fact]
    public void Enqueue_FreshRank1_AfterMoveToFront_GoesBeforeFirstHigherRank()
    {
        FairQueue<string> q = new();
        q.Enqueue("alice", "a1");
        q.Enqueue("bob", "b1");
        q.Enqueue("alice", "a2");
        q.MoveToFront(2); // a2 a1 b1 with ranks 1 2 1

        q.Enqueue("carol", "c1");

        List<string> order = [.. q.GetSnapshot().Select(e => e.Item)];
        order.Should().Equal("a2", "c1", "a1", "b1");
    }

    [Fact]
    public void Enqueue_AfterDequeue_KeepsRoundRobinOrder()
    {
        FairQueue<string> q = new();
        q.Enqueue("alice", "a1");
        q.Enqueue("alice", "a2");
        q.Enqueue("bob", "b1");
        q.Dequeue(); // a1 gone: b1 a2 (a2 is rank 1 now)
        q.Enqueue("carol", "c1");
        q.Enqueue("bob", "b2");

        List<string> order = [.. q.GetSnapshot().Select(e => e.Item)];
        order.Should().Equal("b1", "a2", "c1", "b2");
    }

    [Fact]
    public void Enqueue_SameRequesterInDifferentCasing_IsOneOwner_AndInterleavesWithOthers()
    {
        // The fair-queueing demo scenario: one requester with three songs, three others with one each.
        // A display name can arrive as "finwo_" from chat and "Finwo_" from a reward; it is one person.
        FairQueue<string> q = new();
        q.Enqueue("HakuTheWolfSpirit", "h1");
        q.Enqueue("finwo_", "f1");
        q.Enqueue("Stoney_Eagle", "s1");
        q.Enqueue("Finwo_", "f2");
        q.Enqueue("Bamo16", "b1");
        q.Enqueue("FINWO_", "f3");

        List<string> order = [.. q.GetSnapshot().Select(e => e.Item)];
        order.Should().Equal("h1", "f1", "s1", "b1", "f2", "f3");
    }

    [Fact]
    public void Dequeue_OfAPlayedSong_LetsTheNextOwnerSongOfWhoeverPlayedItJumpAheadOfLaterSecondSongs()
    {
        // Live 2026-10-15: finwo_'s song was playing while finwo_ queued more. Those songs ranked behind
        // it (rank 2+), so they sat behind Bamo16's second song. When the played song left, finwo_'s
        // next song became rank 1 but stayed BEHIND Bamo16's rank-2 song.
        FairQueue<string> q = new();
        q.Enqueue("finwo_", "f0");
        q.Enqueue("Bamo16", "bamo-playing");
        q.Enqueue("HakuTheWolfSpirit", "h1");
        q.Enqueue("Bamo16", "b2");
        q.Enqueue("finwo_", "f1");

        q.Dequeue().Should().Be("f0");

        List<string> order = [.. q.GetSnapshot().Select(e => e.Item)];
        order.Should().Equal("bamo-playing", "h1", "f1", "b2");
    }

    // ─── Peek ────────────────────────────────────────────────────────────────

    [Fact]
    public void Peek_DoesNotRemoveItem()
    {
        FairQueue<string> q = new();
        q.Enqueue("alice", "a1");

        q.Peek().Should().Be("a1");
        q.Count.Should().Be(1);
    }

    // ─── Clear ───────────────────────────────────────────────────────────────

    [Fact]
    public void Clear_EmptiesQueue()
    {
        FairQueue<string> q = new();
        q.Enqueue("alice", "a1");
        q.Enqueue("bob", "b1");

        q.Clear();

        q.IsEmpty.Should().BeTrue();
        q.Count.Should().Be(0);
    }

    // ─── RemoveByOwner ───────────────────────────────────────────────────────

    [Fact]
    public void RemoveByOwner_RemovesAllItemsForOwner()
    {
        FairQueue<string> q = new();
        q.Enqueue("alice", "a1");
        q.Enqueue("alice", "a2");
        q.Enqueue("bob", "b1");

        q.RemoveByOwner("alice").Should().Be(2);

        q.Count.Should().Be(1);
        q.Dequeue().Should().Be("b1");
    }

    [Fact]
    public void RemoveByOwner_OwnerNotPresent_ReturnsZero()
    {
        FairQueue<string> q = new();
        q.Enqueue("alice", "a1");

        q.RemoveByOwner("nobody").Should().Be(0);
        q.Count.Should().Be(1);
    }

    // ─── GetSnapshot ─────────────────────────────────────────────────────────

    [Fact]
    public void GetSnapshot_ReturnsCurrentState()
    {
        FairQueue<string> q = new();
        q.Enqueue("alice", "a1");
        q.Enqueue("bob", "b1");

        IReadOnlyList<(string Item, int Rank, string OwnerKey)> snapshot = q.GetSnapshot();

        snapshot.Should().HaveCount(2);
        snapshot.Should().Contain(s => s.Item == "a1" && s.OwnerKey == "alice");
        snapshot.Should().Contain(s => s.Item == "b1" && s.OwnerKey == "bob");
    }

    // ─── Thread safety ───────────────────────────────────────────────────────

    [Fact]
    public async Task Enqueue_ConcurrentAccess_DoesNotCorruptState()
    {
        FairQueue<int> q = new();
        const int iterations = 100;

        IEnumerable<Task> tasks = Enumerable
            .Range(0, 10)
            .Select(ownerId =>
                Task.Run(() =>
                {
                    for (int i = 0; i < iterations; i++)
                        q.Enqueue($"owner{ownerId}", ownerId * iterations + i);
                })
            );

        await Task.WhenAll(tasks);

        q.Count.Should().Be(10 * iterations);
    }

    /// <summary>
    /// The 2026-08-25 duplicate-queue incident, as a test. Two API instances were briefly live, so the
    /// SAME song request was processed twice at once; the old code checked "is it already queued?" and
    /// then enqueued in a separate step, so both passes cleared the check and both inserted. One channel
    /// reached 2,644 rows for five distinct tracks and the dashboard showed the same songs repeatedly.
    /// Deciding and inserting under one lock must make exactly ONE of N concurrent attempts win.
    /// </summary>
    [Fact]
    public void TryEnqueueUnique_under_concurrency_admits_exactly_one_copy()
    {
        FairQueue<string> queue = new();
        const string track = "spotify:track:duplicate";
        int admitted = 0;

        Parallel.For(
            0,
            64,
            _ =>
            {
                if (queue.TryEnqueueUnique("viewer", track, queued => queued == track))
                    Interlocked.Increment(ref admitted);
            }
        );

        admitted.Should().Be(1, "only the first of 64 concurrent attempts may be admitted");
        queue
            .GetSnapshot()
            .Should()
            .HaveCount(1, "the queue must hold exactly one copy of the track");
    }

    // ─── The song now playing counts in its owner's share ────────────────────

    [Fact]
    public void NowPlayingOwner_next_request_ranks_second_and_plays_after_other_viewers_first_request()
    {
        FairQueue<string> q = new();
        q.Enqueue("bob", "b1");
        q.SetNowPlayingOwner("alice");

        q.Enqueue("alice", "a2");

        q.GetSnapshot().Select(e => (e.Item, e.Rank)).Should().Equal(("b1", 1), ("a2", 2));
        q.Dequeue().Should().Be("b1");
        q.Dequeue().Should().Be("a2");
    }

    [Fact]
    public void NowPlayingOwner_request_lands_behind_a_first_request_that_arrives_later()
    {
        FairQueue<string> q = new();
        q.SetNowPlayingOwner("alice");
        q.Enqueue("alice", "a2");

        q.Enqueue("bob", "b1");

        q.GetSnapshot().Select(e => e.Item).Should().Equal("b1", "a2");
    }

    [Fact]
    public void NowPlayingOwner_cleared_returns_the_owners_queued_rank_to_one()
    {
        FairQueue<string> q = new();
        q.Enqueue("bob", "b1");
        q.SetNowPlayingOwner("alice");
        q.Enqueue("alice", "a2");

        q.SetNowPlayingOwner(null);

        q.GetSnapshot().Select(e => (e.Item, e.Rank)).Should().Equal(("b1", 1), ("a2", 1));
        q.Enqueue("alice", "a3");
        q.GetSnapshot().Single(e => e.Item == "a3").Rank.Should().Be(2);
    }

    /// <summary>
    /// Stoney, 2026-11-17, with a queue showing his song first and three of Bamo16's in a row: "what happened to
    /// the FAIR queueing?". His song was placed while Bamo16's played; when his own song started, it dropped a
    /// rank but kept its place ahead of Bamo16's first.
    /// </summary>
    [Fact]
    public void When_the_playing_song_changes_owner_the_queue_follows_the_new_ranks()
    {
        FairQueue<string> q = new();
        q.SetNowPlayingOwner("bamo");
        q.Enqueue("bamo", "b1");
        q.Enqueue("bamo", "b2");
        q.Enqueue("stoney", "s1");
        q.Enqueue("stoney", "s2");
        q.Enqueue("bamo", "b3");

        q.Dequeue().Should().Be("s1");
        q.SetNowPlayingOwner("stoney");

        q.GetSnapshot().Select(e => e.Item).Should().Equal("b1", "s2", "b2", "b3");
    }

    [Fact]
    public void NowPlayingOwner_cleared_gives_the_next_request_rank_one_again()
    {
        FairQueue<string> q = new();
        q.SetNowPlayingOwner("alice");
        q.SetNowPlayingOwner(null);

        q.Enqueue("alice", "a2");

        q.GetSnapshot().Single().Rank.Should().Be(1);
    }

    [Fact]
    public void NowPlayingOwner_is_matched_ignoring_case()
    {
        FairQueue<string> q = new();
        q.SetNowPlayingOwner("Alice");

        q.Enqueue("ALICE", "a2");

        q.GetSnapshot().Single().Rank.Should().Be(2);
    }

    [Fact]
    public void NowPlayingOwner_other_owners_are_unchanged()
    {
        FairQueue<string> q = new();
        q.SetNowPlayingOwner("alice");

        q.Enqueue("bob", "b1");
        q.Enqueue("bob", "b2");

        q.GetSnapshot().Select(e => (e.Item, e.Rank)).Should().Equal(("b1", 1), ("b2", 2));
    }

    [Fact]
    public void NowPlayingOwner_ranks_stay_positional_after_a_skip_and_after_MoveToFront()
    {
        FairQueue<string> q = new();
        q.SetNowPlayingOwner("alice");
        q.Enqueue("alice", "a2");
        q.Enqueue("alice", "a3");
        q.Enqueue("bob", "b1");

        q.GetSnapshot().Select(e => e.Item).Should().Equal("b1", "a2", "a3");
        q.RemoveAt(1).Should().BeTrue();
        q.GetSnapshot().Select(e => (e.Item, e.Rank)).Should().Equal(("b1", 1), ("a3", 2));

        q.MoveToFront(1).Should().BeTrue();
        q.GetSnapshot().Select(e => (e.Item, e.Rank)).Should().Equal(("a3", 2), ("b1", 1));

        q.SetNowPlayingOwner(null);
        q.GetSnapshot().Select(e => e.Rank).Should().Equal(1, 1);
    }

    [Fact]
    public void NowPlayingOwner_without_one_set_leaves_ranks_unchanged()
    {
        FairQueue<string> q = new();

        q.Enqueue("alice", "a1");
        q.Enqueue("alice", "a2");
        q.Enqueue("bob", "b1");

        q.GetSnapshot()
            .Select(e => (e.Item, e.Rank))
            .Should()
            .Equal(("a1", 1), ("b1", 1), ("a2", 2));
    }

    [Fact]
    public void A_first_request_lands_behind_the_last_queued_first_request_after_an_operator_move()
    {
        FairQueue<string> queue = new();
        queue.Enqueue("alice", "a1");
        queue.Enqueue("bob", "b1");
        queue.Enqueue("alice", "a2");
        queue.MoveToFront(2); // a2, a1, b1 with ranks 1, 2, 1

        queue.TryEnqueueUnique(
            "carol",
            "c1",
            q => q == "c1",
            isFirstOfStream: q => q is "a1" or "b1"
        );

        queue.GetSnapshot().Select(e => e.Item).Should().Equal("a2", "a1", "b1", "c1");
    }

    [Fact]
    public void A_first_request_with_no_first_request_queued_takes_its_fair_place()
    {
        FairQueue<string> queue = new();
        queue.Enqueue("alice", "a1");
        queue.Enqueue("alice", "a2");

        queue.TryEnqueueUnique("bob", "b1", q => q == "b1", isFirstOfStream: _ => false);

        queue.GetSnapshot().Select(e => e.Item).Should().Equal("a1", "b1", "a2");
    }

    [Fact]
    public void TryEnqueueUnique_admits_a_genuinely_different_track()
    {
        FairQueue<string> queue = new();

        queue.TryEnqueueUnique("viewer", "track:a", q => q == "track:a").Should().BeTrue();
        queue.TryEnqueueUnique("viewer", "track:b", q => q == "track:b").Should().BeTrue();

        queue.GetSnapshot().Should().HaveCount(2, "deduping must not block distinct tracks");
    }
}
