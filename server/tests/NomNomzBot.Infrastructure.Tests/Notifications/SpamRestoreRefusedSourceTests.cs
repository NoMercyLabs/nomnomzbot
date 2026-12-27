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
using Newtonsoft.Json;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Infrastructure.Notifications.Sources;

namespace NomNomzBot.Infrastructure.Tests.Notifications;

/// <summary>Innocent viewers who stay banned must reach the channel, not only the server log.</summary>
public sealed class SpamRestoreRefusedSourceTests
{
    private static readonly Guid ChannelId = Guid.Parse("0192b000-0000-7000-8000-0000000000d1");
    private static readonly DateTime Now = new(2026, 12, 28, 18, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task ARefusedRestore_NamesThePeopleStillBanned_AndTheReason()
    {
        await using ActionRequiredInboxServiceTestDbContext db =
            ActionRequiredInboxServiceTestDbContext.New();
        SpamRestoreRefusedEvent refused = new()
        {
            BroadcasterId = ChannelId,
            AccountIds = ["101", "102"],
            Reason = "missing moderator permission",
        };
        db.EventJournals.Add(
            new EventJournal
            {
                EventId = Guid.NewGuid(),
                BroadcasterId = ChannelId,
                StreamPosition = 1,
                EventType = nameof(SpamRestoreRefusedEvent),
                EventVersion = 1,
                Source = "domain",
                Payload = JsonConvert.SerializeObject(refused),
                Metadata = "{}",
                OccurredAt = Now,
                RecordedAt = Now,
            }
        );
        db.SpamDetections.Add(
            new SpamDetection
            {
                BroadcasterId = ChannelId,
                SubjectPlatformUserId = "101",
                SubjectDisplayName = "KindViewer",
                DetectedAt = Now,
            }
        );
        await db.SaveChangesAsync();
        SpamRestoreRefusedSource source = new(db, new FakeTimeProvider(Now.AddDays(1)));

        Result<List<ActionRequiredItemDto>> result = await source.GetItemsAsync(
            ChannelId,
            new HashSet<string>()
        );

        ActionRequiredItemDto item = result.Value.Should().ContainSingle().Subject;
        item.Count.Should().Be(2);
        item.DeepLinkRoute.Should().Be("banned");
        item.Parameters.Should()
            .Contain("names", "KindViewer, 102")
            .And.Contain("reason", "missing moderator permission");
    }
}
