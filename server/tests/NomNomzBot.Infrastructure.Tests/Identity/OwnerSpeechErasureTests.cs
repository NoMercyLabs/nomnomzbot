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
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Commands.Events;
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Domain.Webhooks.Enums;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// The phrases a streamer said out loud, and the words a viewer typed with a command, a reward, a purchase or a
/// tip, follow the person's erasure and export like their chat does.
/// </summary>
public sealed class OwnerSpeechErasureTests
{
    private const string LivePhrase = "said while live";
    private const string OfflinePhrase = "said while offline";
    private const string OtherPhrase = "said by the other streamer";
    private const int PhraseLimit = 10_000;
    private const string SpeechCategory = "gdpr_erasure_category_spoken_phrases";
    private const string RecordsCategory = "gdpr_erasure_category_records";

    private static readonly Guid OwnChannel = Guid.Parse("0192a000-0000-7000-8000-0000000000a1");
    private static readonly Guid OtherChannel = Guid.Parse("0192a000-0000-7000-8000-0000000000a2");
    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    private static ErasureService Service(SharedPlatformIdFixture people)
    {
        FakeTimeProvider clock = new(new DateTimeOffset(Now));
        AuthTestBuilder.RealTokenProtector(people.Db, out ISubjectKeyService keys);
        return new(
            people.Db,
            new UnitOfWork(people.Db),
            Substitute.For<IIntegrationTokenVault>(),
            keys,
            new ConsentService(people.Db, people.Bus, clock, NullLogger<ConsentService>.Instance),
            Substitute.For<NomNomzBot.Application.Abstractions.Auth.ISessionRevocationService>(),
            people.Bus,
            clock,
            NullLogger<ErasureService>.Instance
        );
    }

    private static RequestErasureRequest Erasure(Guid person) =>
        new(person, null, "self_service", "deployment");

    private static void AddChannel(AppDbContext db, Guid channel, Guid owner, string name) =>
        db.Channels.Add(
            new()
            {
                Id = channel,
                OwnerUserId = owner,
                Name = name,
                NameNormalized = name,
                ExternalChannelId = name,
            }
        );

    private static void AddSegment(AppDbContext db, Guid channel, string text, DateTime at) =>
        db.VoiceTranscriptSegments.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = channel,
                StreamId = "stream-1",
                Text = text,
                SpokenAt = at,
            }
        );

    private static void AddHeard(
        AppDbContext db,
        Guid channel,
        long position,
        string text,
        DateTime at
    )
    {
        VoiceTranscriptHeardEvent heard = new()
        {
            BroadcasterId = channel,
            OccurredAt = new DateTimeOffset(at),
            Text = text,
        };
        AddJournal(
            db,
            channel,
            position,
            nameof(VoiceTranscriptHeardEvent),
            JsonConvert.SerializeObject(heard),
            at
        );
    }

    private static void AddJournal(
        AppDbContext db,
        Guid channel,
        long position,
        string eventType,
        string payload,
        DateTime at
    ) =>
        db.EventJournals.Add(
            new()
            {
                EventId = Guid.CreateVersion7(),
                BroadcasterId = channel,
                StreamPosition = position,
                EventType = eventType,
                EventVersion = 1,
                Source = "domain",
                Payload = payload,
                Metadata = "{}",
                OccurredAt = at,
                RecordedAt = at,
            }
        );

    private static void AddDelivery(AppDbContext db, Guid channel, string eventType, string body) =>
        db.OutboundWebhookDeliveries.Add(
            new()
            {
                BroadcasterId = channel,
                EndpointId = Guid.CreateVersion7(),
                WebhookMessageId = Guid.CreateVersion7(),
                EventType = eventType,
                RenderedBody = body,
                Status = WebhookDeliveryStatus.Pending,
                CreatedAt = Now,
            }
        );

    /// <summary>
    /// The owner said one phrase live (a segment and a journal row) and one offline (a journal row only); the
    /// other streamer said one live.
    /// </summary>
    private static async Task SeedSpeechAsync(SharedPlatformIdFixture people, Guid other)
    {
        AppDbContext db = people.Db;
        AddChannel(db, OwnChannel, people.TwitchPerson, "own");
        AddChannel(db, OtherChannel, other, "other");
        AddSegment(db, OwnChannel, LivePhrase, Now.AddHours(-2));
        AddSegment(db, OtherChannel, OtherPhrase, Now.AddHours(-2));
        AddHeard(db, OwnChannel, 1, LivePhrase, Now.AddHours(-2));
        AddHeard(db, OwnChannel, 2, OfflinePhrase, Now.AddHours(-1));
        AddHeard(db, OtherChannel, 1, OtherPhrase, Now.AddHours(-2));
        AddJournal(db, OwnChannel, 3, "SongChangedEvent", "{\"Title\":\"song\"}", Now);
        AddDelivery(db, OwnChannel, nameof(VoiceTranscriptHeardEvent), LivePhrase);
        AddDelivery(db, OwnChannel, "SongChangedEvent", "song");
        AddDelivery(db, OtherChannel, nameof(VoiceTranscriptHeardEvent), OtherPhrase);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    [Fact]
    public async Task Erasing_a_streamer_leaves_no_spoken_phrase_and_keeps_the_other_channel()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid other = await people.SeedKickPersonAsync();
        await SeedSpeechAsync(people, other);

        Result<ErasureRequestDto> erased = await Service(people)
            .RequestErasureAsync(Erasure(people.TwitchPerson));

        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        AppDbContext db = people.Db;
        db.ChangeTracker.Clear();
        (
            await db
                .VoiceTranscriptSegments.IgnoreQueryFilters()
                .Select(row => row.Text)
                .ToListAsync()
        )
            .Should()
            .Equal(OtherPhrase);
        List<EventJournal> journal = await db
            .EventJournals.AsNoTracking()
            .OrderBy(row => row.Id)
            .ToListAsync();
        journal
            .Where(row => row.BroadcasterId == OwnChannel)
            .Select(row => row.StreamPosition)
            .Should()
            .Equal([1, 2, 3], "the log keeps its rows and their order");
        journal
            .Where(row => row.BroadcasterId == OwnChannel)
            .Should()
            .NotContain(row => row.Payload.Contains("said while"));
        journal.Should().Contain(row => row.Payload == "{\"Title\":\"song\"}");
        journal
            .Single(row => row.BroadcasterId == OtherChannel)
            .Payload.Should()
            .Contain(OtherPhrase);
        (
            await db
                .OutboundWebhookDeliveries.IgnoreQueryFilters()
                .OrderBy(row => row.Id)
                .Select(row => row.RenderedBody)
                .ToListAsync()
        )
            .Should()
            .Equal("song", OtherPhrase);
    }

    [Fact]
    public async Task The_preview_counts_the_spoken_phrases_the_erasure_removes_and_none_afterwards()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid other = await people.SeedKickPersonAsync();
        await SeedSpeechAsync(people, other);
        ErasureService erasure = Service(people);

        Result<ErasurePreviewDto> before = await erasure.PreviewErasureAsync(
            new(people.TwitchPerson, null)
        );
        Result<ErasureRequestDto> erased = await erasure.RequestErasureAsync(
            Erasure(people.TwitchPerson)
        );
        Result<ErasurePreviewDto> after = await erasure.PreviewErasureAsync(
            new(people.TwitchPerson, null)
        );

        before
            .Value.Categories.Should()
            .Contain(
                new ErasurePreviewCategoryDto(SpeechCategory, 4),
                "one segment, two log rows and one stored webhook body hold the phrases"
            );
        erased.Value.RowsAffected.Should().Be(before.Value.TotalRows);
        after
            .Value.Categories.Should()
            .NotContain(category => category.CategoryKey == SpeechCategory);
    }

    [Fact]
    public async Task Erasing_a_viewer_who_owns_no_channel_leaves_every_spoken_phrase()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid viewer = await people.SeedKickPersonAsync();
        await SeedSpeechAsync(people, people.TwitchPerson);

        Result<ErasureRequestDto> erased = await Service(people)
            .RequestErasureAsync(Erasure(viewer));

        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        (await people.Db.VoiceTranscriptSegments.IgnoreQueryFilters().CountAsync()).Should().Be(2);
        (await people.Db.EventJournals.CountAsync(row => row.Payload.Contains("said ")))
            .Should()
            .Be(3);
    }

    [Fact]
    public async Task The_export_of_a_streamer_holds_each_spoken_phrase_once_and_no_other_channels()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid other = await people.SeedKickPersonAsync();
        await SeedSpeechAsync(people, other);

        Result<DataExportDto> export = await Service(people)
            .RequestExportAsync(new(people.TwitchPerson, null, "self_service"));

        export.IsSuccess.Should().BeTrue(export.ErrorMessage);
        JToken? phrases = JObject.Parse(export.Value.Document)["SpokenPhrases"];
        phrases.Should().NotBeNull("the export has a section with the spoken phrases");
        phrases.Select(phrase => (string?)phrase["Text"]).Should().Equal(OfflinePhrase, LivePhrase);
        phrases
            .Select(phrase => (string?)phrase["BroadcasterId"])
            .Should()
            .OnlyContain(channel => channel == OwnChannel.ToString());
        phrases[0]!["SpokenAt"]!.Value<DateTime>().Should().Be(Now.AddHours(-1));
        export.Value.Document.Should().NotContain(OtherPhrase);
    }

    [Fact]
    public async Task The_export_that_leaves_phrases_out_counts_each_spoken_phrase_once()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid other = await people.SeedKickPersonAsync();
        await SeedSpeechAsync(people, other);
        AppDbContext db = people.Db;
        for (int index = 0; index < PhraseLimit; index++)
        {
            DateTime spokenAt = Now.AddDays(-1).AddSeconds(-index);
            AddHeard(db, OwnChannel, index + 10, $"phrase {index}", spokenAt);
            if (index % 2 == 0)
                AddSegment(db, OwnChannel, $"phrase {index}", spokenAt);
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        Result<DataExportDto> export = await Service(people)
            .RequestExportAsync(new(people.TwitchPerson, null, "self_service"));

        export.IsSuccess.Should().BeTrue(export.ErrorMessage);
        JObject document = JObject.Parse(export.Value.Document);
        document["SpokenPhrases"].Should().HaveCount(PhraseLimit);
        document
            .Value<string>("SpokenPhrasesNote")
            .Should()
            .Be("This file holds the newest 10000 of your 10002 spoken phrases.");
        export.Value.SpokenPhrasesIncluded.Should().Be(PhraseLimit);
        export.Value.SpokenPhrasesTotal.Should().Be(PhraseLimit + 2);
    }

    [Fact]
    public async Task The_export_that_holds_every_phrase_carries_no_note()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid other = await people.SeedKickPersonAsync();
        await SeedSpeechAsync(people, other);

        Result<DataExportDto> export = await Service(people)
            .RequestExportAsync(new(people.TwitchPerson, null, "self_service"));

        export.IsSuccess.Should().BeTrue(export.ErrorMessage);
        JObject.Parse(export.Value.Document).ContainsKey("SpokenPhrasesNote").Should().BeFalse();
    }

    private static async Task SeedTypedWordsAsync(
        SharedPlatformIdFixture people,
        Guid person,
        string platformId,
        string words
    )
    {
        AppDbContext db = people.Db;
        db.Redemptions.Add(
            new()
            {
                BroadcasterId = OwnChannel,
                RedemptionId = words,
                RewardId = "reward",
                RewardTitle = "Reward",
                UserId = platformId,
                UserDisplayName = words,
                UserInput = words,
                Cost = 100,
                Status = "fulfilled",
                RedeemedAt = Now,
                UpdatedAt = Now,
            }
        );
        db.CommandUsages.Add(
            new()
            {
                BroadcasterId = OwnChannel,
                CommandNameSnapshot = "say",
                ViewerUserId = person,
                ArgsSnapshot = words,
            }
        );
        db.CatalogPurchases.Add(
            new()
            {
                BroadcasterId = OwnChannel,
                BuyerUserId = person,
                CostPaid = 50,
                ItemNameSnapshot = "Item",
                InputArgs = words,
                CreatedAt = Now,
            }
        );
        db.SupporterEvents.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = OwnChannel,
                SourceKey = "kofi",
                Kind = "tip",
                SupporterDisplayName = words,
                SupporterUserId = person,
                AmountMinor = 500,
                MessageText = words,
                ProviderTransactionId = words,
                PayloadJson = $"{{\"message\":\"{words}\"}}",
                ReceivedAt = Now,
            }
        );
        db.WatchStreaks.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = OwnChannel,
                UserId = platformId,
                UserDisplayName = words,
                CurrentStreak = 3,
            }
        );
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    [Fact]
    public async Task Erasing_a_viewer_removes_the_words_they_typed_and_keeps_the_channels_numbers()
    {
        const string mine = "words of the erased viewer";
        const string theirs = "words of someone else";
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid other = await people.SeedKickPersonAsync();
        await SeedTypedWordsAsync(
            people,
            people.TwitchPerson,
            SharedPlatformIdFixture.SharedId,
            mine
        );
        await SeedTypedWordsAsync(people, other, "someone-else", theirs);
        ErasureService erasure = Service(people);

        Result<ErasurePreviewDto> preview = await erasure.PreviewErasureAsync(
            new(people.TwitchPerson, null)
        );
        Result<ErasureRequestDto> erased = await erasure.RequestErasureAsync(
            Erasure(people.TwitchPerson)
        );
        Result<ErasurePreviewDto> after = await erasure.PreviewErasureAsync(
            new(people.TwitchPerson, null)
        );

        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        preview
            .Value.Categories.Should()
            .Contain(new ErasurePreviewCategoryDto(RecordsCategory, 5));
        erased.Value.RowsAffected.Should().Be(preview.Value.TotalRows);
        after
            .Value.Categories.Should()
            .NotContain(category => category.CategoryKey == RecordsCategory);
        AppDbContext db = people.Db;
        db.ChangeTracker.Clear();
        (
            await db
                .Redemptions.IgnoreQueryFilters()
                .OrderBy(row => row.Id)
                .Select(row => $"{row.UserId}|{row.UserDisplayName}|{row.UserInput}|{row.Cost}")
                .ToListAsync()
        )
            .Should()
            .Equal("erased|Deleted User||100", $"someone-else|{theirs}|{theirs}|100");
        (
            await db
                .CommandUsages.IgnoreQueryFilters()
                .OrderBy(row => row.Id)
                .Select(row => row.ArgsSnapshot)
                .ToListAsync()
        )
            .Should()
            .Equal(null, theirs);
        (
            await db
                .CatalogPurchases.IgnoreQueryFilters()
                .OrderBy(row => row.Id)
                .Select(row => row.InputArgs)
                .ToListAsync()
        )
            .Should()
            .Equal(null, theirs);
        (
            await db
                .SupporterEvents.IgnoreQueryFilters()
                .Where(row => row.SupporterUserId == people.TwitchPerson)
                .Select(row =>
                    $"{row.SupporterDisplayName}|{row.MessageText}|{row.PayloadJson}|{row.AmountMinor}"
                )
                .ToListAsync()
        )
            .Should()
            .Equal("Deleted User||{}|500");
        (
            await db
                .SupporterEvents.IgnoreQueryFilters()
                .Where(row => row.SupporterUserId == other)
                .Select(row => row.MessageText)
                .ToListAsync()
        )
            .Should()
            .Equal(theirs);
        (await db.WatchStreaks.IgnoreQueryFilters().Select(row => row.UserId).ToListAsync())
            .Should()
            .Equal("someone-else");
    }
}
