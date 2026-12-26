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
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.MediaShare.Entities;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Enums;
using NomNomzBot.Domain.Rewards.Entities;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Two people who share one external id: the erasure and the export of the Kick person cover the Kick rows of every
/// table that stores the platform's id, and never a row of the Twitch person with the same number.
/// </summary>
public sealed class SharedPlatformIdErasureTests
{
    private const string TwitchWords = "words of the twitch person";
    private const string KickWords = "words of the kick person";
    private const string MovedAccount = "5151";

    private static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);

    private static ErasureService Service(SharedPlatformIdFixture people)
    {
        AuthTestBuilder.RealTokenProtector(people.Db, out ISubjectKeyService keys);
        return new(
            people.Db,
            new UnitOfWork(people.Db),
            Substitute.For<IIntegrationTokenVault>(),
            keys,
            new ConsentService(
                people.Db,
                people.Bus,
                TimeProvider.System,
                NullLogger<ConsentService>.Instance
            ),
            Substitute.For<NomNomzBot.Application.Abstractions.Auth.ISessionRevocationService>(),
            people.Bus,
            TimeProvider.System,
            NullLogger<ErasureService>.Instance
        );
    }

    private static async Task SeedRowsAsync(
        SharedPlatformIdFixture people,
        string platform,
        Guid person,
        string words
    )
    {
        people.Db.UserTtsVoices.Add(
            new()
            {
                BroadcasterId = SharedPlatformIdFixture.Channel,
                UserId = SharedPlatformIdFixture.SharedId,
                Provider = platform,
                VoiceId = words,
            }
        );
        people.Db.TtsUsageRecords.Add(
            new()
            {
                BroadcasterId = SharedPlatformIdFixture.Channel,
                UserId = SharedPlatformIdFixture.SharedId,
                RequesterPlatform = platform,
                Provider = "edge",
                VoiceId = "voice",
                CharacterCount = words.Length,
                Text = words,
                OccurredAt = Now,
            }
        );
        people.Db.TtsApprovalQueueEntries.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = SharedPlatformIdFixture.Channel,
                RequestedByUserId = person,
                RequestedByTwitchUserId = SharedPlatformIdFixture.SharedId,
                RequesterPlatform = platform,
                OriginalText = words,
                VoiceId = "voice",
                Provider = "edge",
                ExpiresAt = Now,
            }
        );
        people.Db.MediaShareRequests.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = SharedPlatformIdFixture.Channel,
                RequesterUserId = person,
                RequesterTwitchUserId = SharedPlatformIdFixture.SharedId,
                Provider = platform,
                SourceType = MediaShareSourceType.YouTube,
                SourceUrl = "https://www.youtube.com/watch?v=one",
                MediaRef = "one",
                Title = words,
                RequestedAt = Now,
            }
        );
        // AutoMod can hold a line before the bot knows the person, so only the platform's id says whose it is.
        people.Db.ModerationQueueItems.Add(
            new()
            {
                BroadcasterId = SharedPlatformIdFixture.Channel,
                Source = ModerationQueueSource.AutoMod,
                TargetUserId = null,
                TargetTwitchUserId = SharedPlatformIdFixture.SharedId,
                Provider = platform,
                MessageContentSnapshot = words,
            }
        );
        people.Db.Records.Add(
            new()
            {
                BroadcasterId = SharedPlatformIdFixture.Channel,
                UserId = SharedPlatformIdFixture.SharedId,
                Provider = platform,
                RecordType = "redemption",
                Data = "{}",
            }
        );
        await people.Db.SaveChangesAsync();
        people.Db.ChangeTracker.Clear();
    }

    [Fact]
    public async Task Erasing_the_kick_person_keeps_every_row_of_the_twitch_person()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid kickPerson = await people.SeedKickPersonAsync();
        await SeedRowsAsync(people, AuthEnums.Platform.Twitch, people.TwitchPerson, TwitchWords);
        await SeedRowsAsync(people, AuthEnums.Platform.Kick, kickPerson, KickWords);
        ErasureService erasure = Service(people);

        Result<ErasurePreviewDto> preview = await erasure.PreviewErasureAsync(
            new(kickPerson, null)
        );
        Result<ErasureRequestDto> erased = await erasure.RequestErasureAsync(
            new(kickPerson, null, "self_service", "deployment")
        );

        preview
            .Value.Categories.Single(category =>
                category.CategoryKey == "gdpr_erasure_category_records"
            )
            .RowCount.Should()
            .Be(6, "the preview counts one row in each of the six tables");
        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        AppDbContext db = people.Db;
        db.ChangeTracker.Clear();
        (await db.UserTtsVoices.IgnoreQueryFilters().Select(row => row.VoiceId).ToListAsync())
            .Should()
            .Equal(TwitchWords);
        (
            await db
                .TtsApprovalQueueEntries.IgnoreQueryFilters()
                .Select(row => row.OriginalText)
                .ToListAsync()
        )
            .Should()
            .Equal(TwitchWords);
        (await db.MediaShareRequests.IgnoreQueryFilters().Select(row => row.Title).ToListAsync())
            .Should()
            .Equal(TwitchWords);
        (
            await db
                .ModerationQueueItems.IgnoreQueryFilters()
                .Select(row => row.MessageContentSnapshot)
                .ToListAsync()
        )
            .Should()
            .Equal(TwitchWords);
        (await db.Records.IgnoreQueryFilters().Select(row => row.Provider).ToListAsync())
            .Should()
            .Equal(AuthEnums.Platform.Twitch);
        await people.AssertTwitchPersonUnchangedAsync();
    }

    [Fact]
    public async Task Erasing_the_kick_person_keeps_the_spoken_characters_without_the_person()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid kickPerson = await people.SeedKickPersonAsync();
        await SeedRowsAsync(people, AuthEnums.Platform.Twitch, people.TwitchPerson, TwitchWords);
        await SeedRowsAsync(people, AuthEnums.Platform.Kick, kickPerson, KickWords);

        await Service(people)
            .RequestErasureAsync(new(kickPerson, null, "self_service", "deployment"));

        var usage = await people
            .Db.TtsUsageRecords.IgnoreQueryFilters()
            .AsNoTracking()
            .OrderBy(row => row.Id)
            .Select(row => new
            {
                row.UserId,
                row.Text,
                row.CharacterCount,
            })
            .ToListAsync();
        usage
            .Should()
            .Equal(
                new
                {
                    UserId = SharedPlatformIdFixture.SharedId,
                    Text = (string?)TwitchWords,
                    CharacterCount = TwitchWords.Length,
                },
                new
                {
                    UserId = "erased",
                    Text = (string?)null,
                    CharacterCount = KickWords.Length,
                }
            );
    }

    /// <summary>
    /// The Twitch person had a second account that they unlinked. The Kick person has the same number as their
    /// Twitch account, and took over the unlinked account afterwards.
    /// </summary>
    private static async Task<Guid> SeedUnlinkedAccountThatMovedAsync(
        SharedPlatformIdFixture people
    )
    {
        Guid kickPerson = await people.SeedKickPersonAsync();
        people.Db.UserIdentities.AddRange(
            new()
            {
                UserId = people.TwitchPerson,
                Provider = AuthEnums.Platform.YouTube,
                ProviderUserId = MovedAccount,
                ProviderUsername = "first_holder",
                LinkedAt = Now.AddDays(-9),
                DeletedAt = Now,
            },
            new()
            {
                UserId = kickPerson,
                Provider = AuthEnums.Platform.YouTube,
                ProviderUserId = MovedAccount,
                ProviderUsername = "next_holder",
                LinkedAt = Now.AddHours(1),
            }
        );
        people.Db.Records.AddRange(
            Line(SharedPlatformIdFixture.SharedId, AuthEnums.Platform.Twitch, "own twitch", Now),
            Line(MovedAccount, AuthEnums.Platform.YouTube, "own unlinked", Now.AddDays(-1)),
            Line(SharedPlatformIdFixture.SharedId, AuthEnums.Platform.Kick, "stranger kick", Now),
            Line(MovedAccount, AuthEnums.Platform.YouTube, "stranger moved", Now.AddDays(1))
        );
        await people.Db.SaveChangesAsync();
        people.Db.ChangeTracker.Clear();
        return kickPerson;
    }

    private static Domain.Platform.Entities.Record Line(
        string account,
        string platform,
        string words,
        DateTime writtenAt
    ) =>
        new()
        {
            BroadcasterId = SharedPlatformIdFixture.Channel,
            UserId = account,
            Provider = platform,
            RecordType = "song_request",
            Data = words,
            CreatedAt = writtenAt,
        };

    [Theory]
    [InlineData(true, new[] { "own twitch", "own unlinked" })]
    [InlineData(false, new[] { "stranger kick", "stranger moved" })]
    public async Task Export_and_erasure_cover_both_accounts_of_one_person_and_nothing_of_the_other(
        bool firstHolder,
        string[] theirs
    )
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid kickPerson = await SeedUnlinkedAccountThatMovedAsync(people);
        Guid person = firstHolder ? people.TwitchPerson : kickPerson;
        ErasureService service = Service(people);

        Result<DataExportDto> export = await service.RequestExportAsync(
            new(person, null, "self_service")
        );
        List<string> before = await people.Db.Records.Select(row => row.Data).ToListAsync();
        await service.RequestErasureAsync(new(person, null, "self_service", "deployment"));

        JObject document = JObject.Parse(export.Value.Document);
        document
            .SelectTokens("Records[*].Data")
            .Select(data => data.ToString())
            .Should()
            .BeEquivalentTo(theirs);
        document
            .SelectTokens("UserIdentities[*].ProviderUserId")
            .Select(id => id.ToString())
            .Should()
            .BeEquivalentTo([SharedPlatformIdFixture.SharedId, MovedAccount]);
        List<string> left = await people.Db.Records.Select(row => row.Data).ToListAsync();
        before.Except(left).Should().BeEquivalentTo(theirs, "both read the same accounts");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_next_holder_gets_no_kept_row_of_the_first_holder(bool firstHolderErased)
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid nextHolder = await SeedUnlinkedAccountThatMovedAsync(people);
        people.Db.SpamDetections.AddRange(
            Detection("first holder's line", Now.AddDays(-1)),
            Detection("next holder's line", Now.AddDays(1))
        );
        await people.Db.SaveChangesAsync();
        people.Db.ChangeTracker.Clear();
        ErasureService service = Service(people);
        if (firstHolderErased)
            await service.RequestErasureAsync(
                new(people.TwitchPerson, null, "self_service", "deployment")
            );

        Result<DataExportDto> export = await service.RequestExportAsync(
            new(nextHolder, null, "self_service")
        );

        JObject document = JObject.Parse(export.Value.Document);
        document
            .SelectTokens("SpamDetections[*].MessageText")
            .Select(text => text.ToString())
            .Should()
            .Equal("next holder's line");
    }

    [Theory]
    [InlineData(true, "first holder's wish")]
    [InlineData(false, "next holder's wish")]
    public async Task A_redemption_belongs_to_who_held_the_twitch_account_when_it_was_redeemed(
        bool firstHolder,
        string theirs
    )
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid kickPerson = await people.SeedKickPersonAsync();
        await people
            .Db.UserIdentities.Where(row => row.UserId == people.TwitchPerson)
            .ExecuteUpdateAsync(row => row.SetProperty(identity => identity.DeletedAt, Now));
        people.Db.UserIdentities.Add(
            new()
            {
                UserId = kickPerson,
                Provider = AuthEnums.Platform.Twitch,
                ProviderUserId = SharedPlatformIdFixture.SharedId,
                ProviderUsername = "next_holder",
                LinkedAt = Now.AddHours(1),
            }
        );
        people.Db.Redemptions.AddRange(
            Redemption("first holder's wish", redeemedAt: Now.AddDays(-1)),
            Redemption("next holder's wish", redeemedAt: Now.AddDays(1))
        );
        await people.Db.SaveChangesAsync();
        people.Db.ChangeTracker.Clear();

        Result<DataExportDto> export = await Service(people)
            .RequestExportAsync(
                new(firstHolder ? people.TwitchPerson : kickPerson, null, "self_service")
            );

        JObject
            .Parse(export.Value.Document)
            .SelectTokens("Redemptions[*].UserInput")
            .Select(text => text.ToString())
            .Should()
            .Equal(theirs);
    }

    private static SpamDetection Detection(string words, DateTime writtenAt) =>
        new()
        {
            BroadcasterId = SharedPlatformIdFixture.Channel,
            SubjectPlatformUserId = MovedAccount,
            Provider = AuthEnums.Platform.YouTube,
            MessageText = words,
            CreatedAt = writtenAt,
        };

    private static Redemption Redemption(string words, DateTime redeemedAt) =>
        new()
        {
            BroadcasterId = SharedPlatformIdFixture.Channel,
            RedemptionId = words,
            RewardId = "reward",
            RewardTitle = "Reward",
            UserId = SharedPlatformIdFixture.SharedId,
            UserDisplayName = "Moved Account",
            UserInput = words,
            Status = "fulfilled",
            RedeemedAt = redeemedAt,
        };

    [Fact]
    public async Task The_export_of_the_kick_person_holds_their_rows_and_none_of_the_twitch_person()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid kickPerson = await people.SeedKickPersonAsync();
        await SeedRowsAsync(people, AuthEnums.Platform.Twitch, people.TwitchPerson, TwitchWords);
        await SeedRowsAsync(people, AuthEnums.Platform.Kick, kickPerson, KickWords);

        Result<DataExportDto> export = await Service(people)
            .RequestExportAsync(new(kickPerson, null, "self_service"));

        export.IsSuccess.Should().BeTrue(export.ErrorMessage);
        export.Value.Document.Should().NotContain(TwitchWords);
        JObject document = JObject.Parse(export.Value.Document);
        foreach (
            string table in new[]
            {
                "UserTtsVoices",
                "TtsUsageRecords",
                "TtsApprovalQueueEntries",
                "MediaShareRequests",
                "ModerationQueueItems",
            }
        )
            document[table]!
                .ToString()
                .Should()
                .Contain(KickWords, $"{table} holds a row of the Kick person");
        document["Records"]!.Should().ContainSingle();
    }
}
