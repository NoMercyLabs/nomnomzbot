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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Domain.Tts.Events;
using NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Tts;

namespace NomNomzBot.Infrastructure.Tests.Moderation.ViewerContentPurge;

/// <summary>A ban rejects the banned viewer's TTS lines that wait for approval, and tells the dashboard.</summary>
public sealed class TtsApprovalPurgeTests
{
    private static readonly Guid Channel = Guid.Parse("0192d000-0000-7000-8000-00000000e001");

    private static TtsApprovalQueueEntry Row(string twitchId, string status) =>
        new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = Channel,
            RequestedByUserId = Guid.NewGuid(),
            RequestedByTwitchUserId = twitchId,
            OriginalText = "made-up line",
            VoiceId = "voice-1",
            Status = status,
            CreatedAt = new(2026, 12, 13, 11, 0, 0, DateTimeKind.Utc),
            ExpiresAt = new(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc),
        };

    [Fact]
    public async Task A_ban_rejects_the_pending_lines_of_that_viewer_only_and_publishes_the_review()
    {
        TtsTestDbContext db = TtsTestDbContext.New();
        TtsApprovalQueueEntry first = Row("troll-1", "pending");
        TtsApprovalQueueEntry second = Row("troll-1", "pending");
        TtsApprovalQueueEntry alreadyApproved = Row("troll-1", "approved");
        TtsApprovalQueueEntry friend = Row("friend-1", "pending");
        db.TtsApprovalQueueEntries.AddRange(first, second, alreadyApproved, friend);
        await db.SaveChangesAsync();
        RecordingEventBus bus = new();
        FakeTimeProvider clock = new(new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero));
        TtsApprovalPurge sut = new(db, bus, clock);

        int removed = await sut.PurgeAsync(
            new(Channel, "twitch", "troll-1", "Troll", "troll", "mod-1")
        );

        removed.Should().Be(2);
        Dictionary<Guid, string> status = await db.TtsApprovalQueueEntries.ToDictionaryAsync(
            e => e.Id,
            e => e.Status
        );
        status[first.Id].Should().Be("rejected");
        status[second.Id].Should().Be("rejected");
        status[alreadyApproved.Id].Should().Be("approved");
        status[friend.Id].Should().Be("pending");
        bus.Published.OfType<TtsUtteranceReviewedEvent>()
            .Select(e => (e.QueueEntryId, e.Decision))
            .Should()
            .BeEquivalentTo([(first.Id, "rejected"), (second.Id, "rejected")]);
        bus.Published.OfType<TtsUtteranceReviewedEvent>()
            .Should()
            .OnlyContain(e => e.ReviewedByUserId == SystemModerator.Id);
    }
}
