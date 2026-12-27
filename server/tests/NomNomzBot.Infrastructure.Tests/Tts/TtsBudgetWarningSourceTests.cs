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
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Domain.Tts.Events;
using NomNomzBot.Infrastructure.Notifications.Sources;

namespace NomNomzBot.Infrastructure.Tests.Tts;

public sealed class TtsBudgetWarningSourceTests
{
    [Fact]
    public async Task Owner_inbox_shows_current_threshold_and_respects_its_dismissal()
    {
        Guid channel = Guid.Parse("019f2a00-0000-7000-8000-000000000001");
        DateTimeOffset now = new(2026, 11, 12, 0, 0, 0, TimeSpan.Zero);
        FakeTimeProvider clock = new(now);
        await using TtsTestDbContext db = TtsTestDbContext.New();
        db.TtsConfigs.Add(
            new TtsConfig
            {
                BroadcasterId = channel,
                ProviderBudgetsJson =
                    "[{\"Provider\":\"azure\",\"MonthlyCharacters\":100,\"Shares\":[]}]",
            }
        );
        db.TtsUsageRecords.Add(
            new TtsUsageRecord
            {
                BroadcasterId = channel,
                UserId = "viewer",
                Provider = "azure",
                Share = "default",
                CharacterCount = 80,
                VoiceId = "voice",
                OccurredAt = now.UtcDateTime,
            }
        );
        await db.SaveChangesAsync();
        TtsBudgetWarningSource source = new(db, clock);

        List<Application.Notifications.Dtos.ActionRequiredItemDto> first = (
            await source.GetItemsAsync(channel, new HashSet<string>())
        ).Value;
        first.Should().ContainSingle();
        first[0].Parameters["threshold"].Should().Be("80");
        first[0].DeepLinkRoute.Should().Be("tts?view=keys");
        (await source.GetItemsAsync(channel, new HashSet<string> { first[0].Id }))
            .Value.Should()
            .BeEmpty();

        db.TtsUsageRecords.Add(
            new TtsUsageRecord
            {
                BroadcasterId = channel,
                UserId = "viewer",
                Provider = "azure",
                Share = "default",
                CharacterCount = 20,
                VoiceId = "voice",
                OccurredAt = now.UtcDateTime,
            }
        );
        await db.SaveChangesAsync();

        List<Application.Notifications.Dtos.ActionRequiredItemDto> full = (
            await source.GetItemsAsync(channel, new HashSet<string> { first[0].Id })
        ).Value;
        full.Should().ContainSingle();
        full[0].Parameters["threshold"].Should().Be("100");
    }

    [Fact]
    public async Task A_refusal_on_the_monthly_allowance_is_raised_for_this_month_only()
    {
        Guid channel = Guid.Parse("019f2a00-0000-7000-8000-000000000001");
        DateTimeOffset now = new(2026, 11, 12, 0, 0, 0, TimeSpan.Zero);
        FakeTimeProvider clock = new(now);
        await using TtsTestDbContext db = TtsTestDbContext.New();
        TtsBudgetWarningSource source = new(db, clock);

        db.EventJournals.Add(Refusal(channel, 1, "monthly_limit", now.UtcDateTime.AddMonths(-1)));
        db.EventJournals.Add(Refusal(channel, 2, "too_long", now.UtcDateTime));
        await db.SaveChangesAsync();
        (await source.GetItemsAsync(channel, new HashSet<string>())).Value.Should().BeEmpty();

        db.EventJournals.Add(Refusal(channel, 3, "monthly_limit", now.UtcDateTime));
        await db.SaveChangesAsync();

        Application.Notifications.Dtos.ActionRequiredItemDto item = (
            await source.GetItemsAsync(channel, new HashSet<string>())
        )
            .Value.Should()
            .ContainSingle()
            .Subject;
        item.MessageKey.Should().Be("attention_tts_monthly_message");
        item.Severity.Should().Be("critical");
    }

    private static EventJournal Refusal(
        Guid channel,
        long position,
        string reason,
        DateTime occurredAt
    ) =>
        new()
        {
            EventId = Guid.NewGuid(),
            BroadcasterId = channel,
            StreamPosition = position,
            EventType = nameof(TtsUtteranceRejectedEvent),
            EventVersion = 1,
            Source = "domain",
            Payload = JsonConvert.SerializeObject(
                new TtsUtteranceRejectedEvent
                {
                    BroadcasterId = channel,
                    Reason = reason,
                    RequestedByTwitchUserId = "100",
                }
            ),
            Metadata = "{}",
            OccurredAt = occurredAt,
            RecordedAt = occurredAt,
        };
}
