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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Domain.MediaShare.Entities;
using NomNomzBot.Domain.MediaShare.Events;
using NomNomzBot.Infrastructure.Notifications.Sources;

namespace NomNomzBot.Infrastructure.Tests.MediaShare;

public sealed class MediaRefundFailedSourceTests
{
    private static readonly Guid Channel = Guid.NewGuid();

    [Fact]
    public async Task An_owed_refund_is_one_inbox_item_until_it_is_paid()
    {
        using MediaShareTestDbContext db = MediaShareTestDbContext.New();
        FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero));
        MediaShareRequest owed = Request("Ada", ledgerEntryId: 42);
        MediaShareRequest paid = Request("Grace", ledgerEntryId: null);
        db.MediaShareRequests.AddRange(owed, paid);
        db.Set<EventJournal>()
            .AddRange(
                Failure(1, owed.Id, clock.GetUtcNow().UtcDateTime.AddHours(-2)),
                Failure(2, owed.Id, clock.GetUtcNow().UtcDateTime.AddHours(-1)),
                Failure(3, paid.Id, clock.GetUtcNow().UtcDateTime.AddHours(-1))
            );
        await db.SaveChangesAsync();
        MediaRefundFailedSource source = new(db, clock);

        Result<List<ActionRequiredItemDto>> result = await source.GetItemsAsync(
            Channel,
            new HashSet<string>()
        );

        ActionRequiredItemDto item = result.Value.Should().ContainSingle().Subject;
        item.Id.Should().Be("media-refund-failed:" + owed.Id);
        item.MessageKey.Should().Be("attention_media_refund_failed_message");
        item.Parameters["viewerName"].Should().Be("Ada");
        item.Parameters["amount"].Should().Be("100");
        item.DeepLinkRoute.Should().Be("economy");

        Result<List<ActionRequiredItemDto>> dismissed = await source.GetItemsAsync(
            Channel,
            new HashSet<string> { item.Id }
        );

        dismissed.Value.Should().BeEmpty();
    }

    private static MediaShareRequest Request(string requester, long? ledgerEntryId) =>
        new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = Channel,
            RequesterUserId = Guid.NewGuid(),
            RequesterTwitchUserId = requester,
            SourceType = MediaShareSourceType.TwitchClip,
            SourceUrl = "https://clips.twitch.tv/abc",
            MediaRef = "abc",
            Status = MediaShareStatus.Skipped,
            EntryCostLedgerEntryId = ledgerEntryId,
        };

    private static EventJournal Failure(long id, Guid requestId, DateTime occurredAt) =>
        new()
        {
            Id = id,
            EventId = Guid.NewGuid(),
            BroadcasterId = Channel,
            StreamPosition = id,
            EventType = nameof(MediaRefundFailedEvent),
            Source = "domain",
            Payload = $$"""{"RequestId":"{{requestId}}","Amount":100}""",
            Metadata = "{}",
            OccurredAt = occurredAt,
            RecordedAt = occurredAt,
        };
}
