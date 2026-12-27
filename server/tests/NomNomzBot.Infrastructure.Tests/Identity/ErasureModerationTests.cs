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

using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Moderation;
using Record = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// An erasure never lifts a ban or a strike: not of the person, and not of the people they moderated. What protects
/// nobody any more goes, and what stays holds no name and no words.
/// </summary>
public sealed class ErasureModerationTests
{
    private const string Person = SharedPlatformIdFixture.SharedId;
    private const string PersonName = "Twitch Person";
    private const string Viewer = "7777";
    private const string Owner = "9000";
    private const string Words = "words nobody may keep";
    private const string Erased = PersonTableEraser.ErasedId;

    private static readonly Guid Channel = SharedPlatformIdFixture.Channel;
    private static readonly DateTime Now = SharedPlatformIdFixture.Tomorrow;
    private static readonly DateTime Struck = Now.AddHours(-3);

    private static async Task<SharedPlatformIdFixture> PeopleAsync(
        string platform = AuthEnums.Platform.Twitch,
        string channelAccount = Owner
    )
    {
        SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        people.Db.Channels.Add(
            new()
            {
                Id = Channel,
                OwnerUserId = people.TwitchPerson,
                Name = "channel",
                NameNormalized = "channel",
                Provider = platform,
                TwitchChannelId = (platform == AuthEnums.Platform.Twitch) switch
                {
                    true => channelAccount,
                    false => null,
                },
                ExternalChannelId = channelAccount,
            }
        );
        await people.Db.SaveChangesAsync();
        return people;
    }

    private static async Task<Guid> KnowAsync(
        SharedPlatformIdFixture people,
        string id,
        string platform = AuthEnums.Platform.Twitch
    )
    {
        Result<UserDto> user = await people.Users.GetOrCreateAsync(
            id,
            $"login_{id}",
            $"Name {id}",
            platform
        );
        return Guid.Parse(user.Value.Id);
    }

    private static ErasureService Service(SharedPlatformIdFixture people) =>
        people.Erasure(new FakeTimeProvider(new DateTimeOffset(Now)));

    private static async Task<ErasureRequestDto> EraseAsync(SharedPlatformIdFixture people)
    {
        await people.Db.SaveChangesAsync();
        Result<ErasureRequestDto> erased = await Service(people)
            .RequestErasureAsync(new(people.TwitchPerson, null, "self_service", "deployment"));
        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        people.Db.ChangeTracker.Clear();
        return erased.Value;
    }

    private static async Task<DateTime?> LastStrikeAsync(
        SharedPlatformIdFixture people,
        string account,
        string platform = AuthEnums.Platform.Twitch
    )
    {
        await people.Db.SaveChangesAsync();
        IReadOnlyDictionary<string, DateTime> strikes = await UpheldStrikes.LastAsync(
            people.Db,
            Channel,
            platform,
            [account],
            CancellationToken.None
        );
        return strikes.TryGetValue(account, out DateTime at) switch
        {
            true => at,
            false => null,
        };
    }

    private static ModerationHistoryEntry History(
        Guid subject,
        string account,
        string action,
        Guid? moderator,
        string? moderatorAccount,
        string platform = AuthEnums.Platform.Twitch
    ) =>
        new()
        {
            BroadcasterId = Channel,
            SubjectUserId = subject,
            SubjectTwitchUserId = account,
            Provider = platform,
            ActionType = action,
            ModeratorUserId = moderator,
            ModeratorTwitchUserId = moderatorAccount,
            ModeratorDisplayName = PersonName,
            Reason = Words,
            OccurredAt = Struck,
        };

    private static SpamDetection Detection(string account) =>
        new()
        {
            BroadcasterId = Channel,
            SubjectPlatformUserId = account,
            SubjectDisplayName = PersonName,
            Provider = AuthEnums.Platform.Twitch,
            MessageText = Words,
            Skeleton = Words,
            Signals = nameof(ContentSignal.CorpusMatch),
            Outcome = SpamOutcome.DeleteAndQueue,
            DetectedAt = Struck,
        };

    private static ChatMessage Line(string id, string account, DateTime? deletedAt) =>
        new()
        {
            Id = id,
            BroadcasterId = Channel,
            UserId = account,
            Username = PersonName,
            DisplayName = PersonName,
            UserType = "viewer",
            ColorHex = "#123456",
            Message = Words,
            SystemText = Words,
            Fragments = [new() { Type = "text", Text = Words }],
            ReplyParentMessageBody = Words,
            DeletedAt = deletedAt,
        };

    private static Record Logged(string type, string actor, object data) =>
        new()
        {
            BroadcasterId = Channel,
            RecordType = type,
            UserId = actor,
            Data = JsonSerializer.Serialize(data),
        };

    private static Record Deletion(string messageId, string actor) =>
        new()
        {
            BroadcasterId = Channel,
            RecordType = ChatAuditActionData.RecordType,
            UserId = actor,
            Data = ChatAuditActionData.Deletion(messageId),
        };

    private static void AddStrike(
        SharedPlatformIdFixture people,
        string source,
        Guid subject,
        string account,
        Guid moderator,
        string moderatorAccount
    )
    {
        switch (source)
        {
            case "timeout":
                people.Db.Add(History(subject, account, source, moderator, moderatorAccount));
                break;
            case "spam":
                people.Db.Add(Detection(account));
                break;
            default:
                people.Db.AddRange(
                    Line("line-1", account, Struck),
                    Deletion("line-1", moderator.ToString())
                );
                break;
        }
    }

    [Theory]
    [InlineData("timeout")]
    [InlineData("spam")]
    [InlineData("deleted line")]
    public async Task An_erasure_leaves_the_strikes_of_the_person(string source)
    {
        using SharedPlatformIdFixture people = await PeopleAsync();
        Guid moderator = await KnowAsync(people, Viewer);
        AddStrike(people, source, people.TwitchPerson, Person, moderator, Viewer);
        (await LastStrikeAsync(people, Person)).Should().Be(Struck);

        await EraseAsync(people);

        (await LastStrikeAsync(people, Person)).Should().Be(Struck);
    }

    [Theory]
    [InlineData("timeout")]
    [InlineData("deleted line")]
    public async Task An_erasure_leaves_the_strikes_the_person_gave_as_a_moderator(string source)
    {
        using SharedPlatformIdFixture people = await PeopleAsync();
        Guid viewer = await KnowAsync(people, Viewer);
        AddStrike(people, source, viewer, Viewer, people.TwitchPerson, Person);
        (await LastStrikeAsync(people, Viewer)).Should().Be(Struck);

        await EraseAsync(people);

        (await LastStrikeAsync(people, Viewer)).Should().Be(Struck);
        (await people.Db.Records.CountAsync(record => record.UserId != Erased)).Should().Be(0);
    }

    [Fact]
    public async Task An_unban_the_person_gave_as_a_moderator_still_counts_after_their_erasure()
    {
        using SharedPlatformIdFixture people = await PeopleAsync(AuthEnums.Platform.Kick);
        Guid viewer = await KnowAsync(people, Viewer, AuthEnums.Platform.Kick);
        Record unban = Logged(
            ModerationActionRecord.RecordType,
            Person,
            new ModerationActionData
            {
                Action = "unban",
                TargetUserId = Viewer,
                Provider = AuthEnums.Platform.Kick,
            }
        );
        unban.CreatedAt = Struck.AddHours(1);
        people.Db.AddRange(
            History(
                viewer,
                Viewer,
                ModerationHistoryEntryKinds.Ban,
                moderator: null,
                moderatorAccount: null,
                AuthEnums.Platform.Kick
            ),
            unban
        );
        (await LastStrikeAsync(people, Viewer, AuthEnums.Platform.Kick)).Should().BeNull();

        await EraseAsync(people);

        (await LastStrikeAsync(people, Viewer, AuthEnums.Platform.Kick)).Should().BeNull();
    }

    [Fact]
    public async Task A_timeout_of_the_owners_own_games_becomes_no_strike_when_the_owner_erases()
    {
        using SharedPlatformIdFixture people = await PeopleAsync(channelAccount: Person);
        Guid viewer = await KnowAsync(people, Viewer);
        AddStrike(people, "timeout", viewer, Viewer, people.TwitchPerson, Person);
        (await LastStrikeAsync(people, Viewer)).Should().BeNull();

        await EraseAsync(people);

        (await LastStrikeAsync(people, Viewer)).Should().BeNull();
        ModerationHistoryEntry entry = await people.Db.ModerationHistoryEntries.SingleAsync();
        entry.ModeratorDisplayName.Should().Be(Erased);
    }

    [Fact]
    public async Task A_kept_chat_line_holds_only_the_account_and_the_decision()
    {
        using SharedPlatformIdFixture people = await PeopleAsync();
        people.Db.AddRange(
            Line("struck", Person, Struck),
            Deletion("struck", Owner),
            Line("removed by a purge", Person, Struck),
            Line("normal", Person, null),
            Line("of the viewer", Viewer, null)
        );

        await EraseAsync(people);

        List<ChatMessage> lines = await people
            .Db.ChatMessages.IgnoreQueryFilters()
            .OrderBy(line => line.UserId)
            .ToListAsync();
        lines.Select(line => line.Id).Should().Equal("struck", "of the viewer");
        lines[0].DeletedAt.Should().Be(Struck);
        lines[0].Fragments.Should().BeEmpty();
        JsonSerializer.Serialize(lines[0]).Should().NotContainAny(Words, PersonName, "#123456");
        lines[1].Message.Should().Be(Words);
        lines[1].Fragments.Should().ContainSingle();
    }

    [Fact]
    public async Task A_record_about_the_person_keeps_the_decision_and_loses_name_and_words()
    {
        using SharedPlatformIdFixture people = await PeopleAsync();
        people.Db.AddRange(
            Logged(
                ModerationActionRecord.RecordType,
                Owner,
                new
                {
                    Action = "ban",
                    TargetUserId = Person,
                    TargetUsername = PersonName,
                    Reason = Words,
                    Origin = "shared_chat",
                }
            ),
            Logged(
                ModerationActionRecord.RecordType,
                Owner,
                new ModerationActionData
                {
                    Action = "ban",
                    TargetUserId = Person,
                    Provider = AuthEnums.Platform.Kick,
                    TargetUsername = "kick namesake",
                }
            ),
            Logged("user_note", Owner, new { SubjectTwitchUserId = Person, Content = Words }),
            Logged("user_note", Owner, new { SubjectTwitchUserId = Viewer, Content = Person }),
            Logged("SongRequest", Person, new { Title = Words })
        );

        await EraseAsync(people);

        List<Record> records = await people
            .Db.Records.IgnoreQueryFilters()
            .OrderBy(record => record.Id)
            .ToListAsync();
        records
            .Select(record => record.Data)
            .Should()
            .Equal(
                $$"""{"Action":"ban","TargetUserId":"{{Person}}","TargetUsername":null,"Reason":null,"Origin":"shared_chat"}""",
                $$"""{"Action":"ban","TargetUserId":"{{Person}}","Provider":"kick","TargetUsername":"kick namesake","Reason":null,"DurationSeconds":null}""",
                $$"""{"SubjectTwitchUserId":"{{Viewer}}","Content":"{{Person}}"}"""
            );
        records.Should().OnlyContain(record => record.UserId == Owner);
    }

    [Theory]
    [InlineData("chat")]
    [InlineData("dashboard")]
    public async Task A_note_the_person_wrote_about_a_viewer_stays_without_its_author(string from)
    {
        using SharedPlatformIdFixture people = await PeopleAsync();
        string author = (from == "chat") switch
        {
            true => Person,
            false => people.TwitchPerson.ToString(),
        };
        people.Db.AddRange(
            Logged("user_note", author, new { SubjectTwitchUserId = Viewer, Content = Words }),
            Logged("user_note", author, new { SubjectTwitchUserId = Person, Content = Words })
        );

        await EraseAsync(people);

        (await people.Db.Records.IgnoreQueryFilters().ToListAsync())
            .Select(record => (record.UserId, record.Data))
            .Should()
            .Equal((Erased, $$"""{"SubjectTwitchUserId":"{{Viewer}}","Content":"{{Words}}"}"""));
    }

    [Fact]
    public async Task Moderation_rows_that_protect_nobody_any_more_go_and_the_others_stay_nameless()
    {
        using SharedPlatformIdFixture people = await PeopleAsync();
        Guid person = people.TwitchPerson;
        RaidWave[] waves =
        [
            .. new[] { Member(null), Member(Now) }.Select(member => new RaidWave
            {
                BroadcasterId = Channel,
                Provider = AuthEnums.Platform.Twitch,
                Trigger = RaidWaveTriggers.Burst,
                Members = [member],
            }),
        ];
        MassBanBatch batch = new()
        {
            OperatorUserId = Guid.CreateVersion7(),
            OperatorDisplayName = "operator",
            Targets =
            [
                new() { TwitchUserId = Person, Reason = Words },
                new()
                {
                    TwitchUserId = Person,
                    Reason = Words,
                    ProcessedAt = Now,
                    Banned = true,
                },
                new()
                {
                    TwitchUserId = Person,
                    Reason = Words,
                    ProcessedAt = Now,
                },
            ],
        };
        SpamDetection onlyFlagged = Detection(Person);
        onlyFlagged.Outcome = SpamOutcome.Flag;
        SpamDetection rehearsed = Detection(Person);
        rehearsed.WasDryRun = true;
        SpamDetection overturned = Detection(Person);
        overturned.OverturnedAt = Now;
        SpamDetection tooYoung = Detection(Person);
        tooYoung.Signals = nameof(ContentSignal.AccountAgeGate);
        SpamDetection held = Detection(Person);
        people.Db.AddRange(waves);
        people.Db.AddRange(
            batch,
            held,
            onlyFlagged,
            rehearsed,
            overturned,
            tooYoung,
            FollowBlock(restoredAt: null, dryRun: false),
            FollowBlock(restoredAt: Now, dryRun: false),
            FollowBlock(restoredAt: null, dryRun: true),
            Block(person, NetworkBlockStatus.Active, ""),
            Block(person, NetworkBlockStatus.Lifted, Channel.ToString()),
            Block(person, NetworkBlockStatus.Lifted, ""),
            Nuke(person, NetworkNukeStatus.Active),
            Nuke(person, NetworkNukeStatus.Reverted),
            YouTubeBan(deletedAt: null),
            YouTubeBan(deletedAt: Now)
        );
        people.Db.UserIdentities.Add(
            new()
            {
                UserId = person,
                Provider = AuthEnums.Platform.YouTube,
                ProviderUserId = "UC-person",
                ProviderUsername = "yt",
                LinkedAt = Now.AddDays(-30),
            }
        );

        await EraseAsync(people);

        (await people.Db.SpamDetections.IgnoreQueryFilters().SingleAsync())
            .Should()
            .BeEquivalentTo(
                new
                {
                    held.Id,
                    held.Outcome,
                    SubjectDisplayName = PersonTableEraser.ErasedDisplayName,
                    MessageText = "",
                    Skeleton = "",
                }
            );
        FollowBotBlock follow = await people.Db.FollowBotBlocks.SingleAsync();
        (follow.RestoredAt, follow.WasDryRun, follow.SubjectUsername)
            .Should()
            .Be((null, false, Erased));
        (await people.Db.NetworkBlocks.OrderBy(row => row.Status).ToListAsync())
            .Select(row => (row.Status, row.LiftFailedChannelIds, row.Reason, row.Justification))
            .Should()
            .Equal(
                (NetworkBlockStatus.Active, "", null, ""),
                (NetworkBlockStatus.Lifted, Channel.ToString(), null, "")
            );
        (await people.Db.NetworkNukeBatches.SingleAsync())
            .Status.Should()
            .Be(NetworkNukeStatus.Active);
        (await people.Db.YouTubeLiveChatBans.IgnoreQueryFilters().SingleAsync())
            .DeletedAt.Should()
            .BeNull();
        (await people.Db.Set<RaidWaveMember>().SingleAsync())
            .Should()
            .BeEquivalentTo(
                new
                {
                    PlatformUserId = Person,
                    Login = Erased,
                    Sample = "",
                    ReleasedAt = (DateTime?)null,
                }
            );
        (await people.Db.Set<MassBanBatchTarget>().ToListAsync())
            .Select(target => (target.ProcessedAt is not null, target.Banned, target.Reason))
            .Should()
            .BeEquivalentTo([(false, false, ""), (true, true, "")]);
    }

    private static RaidWaveMember Member(DateTime? releasedAt) =>
        new()
        {
            PlatformUserId = Person,
            Login = PersonName,
            Mark = RaidWaveMarks.SameText,
            Sample = Words,
            SilencedAt = Struck,
            ReleasedAt = releasedAt,
        };

    private static FollowBotBlock FollowBlock(DateTime? restoredAt, bool dryRun) =>
        new()
        {
            BroadcasterId = Channel,
            SubjectPlatformUserId = Person,
            SubjectUsername = PersonName,
            BlockedAt = Struck,
            RestoredAt = restoredAt,
            WasDryRun = dryRun,
        };

    private static NetworkBlock Block(Guid person, string status, string failedChannels) =>
        new()
        {
            TargetUserId = person,
            TargetTwitchUserId = Person,
            TargetDisplayName = PersonName,
            Reason = Words,
            Justification = Words,
            Status = status,
            LiftFailedChannelIds = failedChannels,
        };

    private static NetworkNukeBatch Nuke(Guid person, string status) =>
        new()
        {
            OriginBroadcasterId = Channel,
            TargetUserId = person,
            TargetTwitchUserId = Person,
            TargetDisplayName = PersonName,
            Reason = Words,
            Status = status,
        };

    private static YouTubeLiveChatBan YouTubeBan(DateTime? deletedAt) =>
        new()
        {
            BroadcasterId = Channel,
            PrimaryBroadcasterId = Channel,
            LiveChatId = "chat",
            BannedChannelId = "UC-person",
            BanId = $"ban-{deletedAt is null}",
            BanType = "permanent",
            DeletedAt = deletedAt,
        };

    [Fact]
    public async Task A_report_about_the_person_stays_while_open_and_a_report_by_them_loses_only_its_author()
    {
        using SharedPlatformIdFixture people = await PeopleAsync();
        Guid viewer = await KnowAsync(people, Viewer);
        people.Db.AddRange(
            Report(people.TwitchPerson, Person, viewer, "open"),
            Report(people.TwitchPerson, Person, viewer, "resolved"),
            Report(viewer, Viewer, people.TwitchPerson, "open")
        );

        await EraseAsync(people);

        List<ViewerReport> reports = await people
            .Db.ViewerReports.OrderBy(report => report.ReportedTwitchUserId)
            .ToListAsync();
        reports
            .Select(report =>
                (report.ReportedTwitchUserId, report.Status, report.ReporterUserId, report.Reason)
            )
            .Should()
            .Equal((Person, "open", viewer, ""), (Viewer, "open", null, Words));
    }

    private static ViewerReport Report(Guid about, string account, Guid by, string status) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = Channel,
            ReportedUserId = about,
            ReportedTwitchUserId = account,
            ReporterUserId = by,
            Reason = Words,
            Status = status,
        };

    [Fact]
    public async Task Staff_columns_say_erased_for_the_person_and_keep_everybody_else()
    {
        using SharedPlatformIdFixture people = await PeopleAsync();
        Guid viewer = await KnowAsync(people, Viewer);
        ModerationHistoryEntry byOther = History(viewer, Viewer, "ban", viewer, Owner);
        byOther.ModeratorDisplayName = "Other Moderator";
        // The bot did not know the moderator yet when this one came in.
        ModerationHistoryEntry byAccount = History(viewer, Viewer, "ban", null, Person);
        ModerationHistoryEntry byNobody = History(viewer, Viewer, "ban", people.TwitchPerson, null);
        people.Db.AddRange(
            History(viewer, Viewer, "ban", people.TwitchPerson, Person),
            byAccount,
            byNobody,
            byOther,
            Batch(people.TwitchPerson, PersonName, "Other Moderator"),
            Batch(viewer, "Other Moderator", PersonName),
            Wave(PersonName, "Other Moderator"),
            Wave("Other Moderator", PersonName)
        );

        await EraseAsync(people);

        (await people.Db.ModerationHistoryEntries.OrderBy(entry => entry.Id).ToListAsync())
            .Select(entry => (entry.ModeratorDisplayName, entry.ModeratorTwitchUserId))
            .Should()
            .BeEquivalentTo([
                (Erased, Erased),
                (Erased, Erased),
                (Erased, null),
                ("Other Moderator", Owner),
            ]);
        (await people.Db.MassBanBatches.ToListAsync())
            .Select(batch => (batch.OperatorDisplayName, batch.DecidedByDisplayName))
            .Should()
            .BeEquivalentTo([(Erased, "Other Moderator"), ("Other Moderator", Erased)]);
        (await people.Db.Set<RaidWave>().Include(wave => wave.Members).ToListAsync())
            .Select(wave => (wave.DecidedBy, wave.Members.Single().ReleasedBy))
            .Should()
            .BeEquivalentTo([(Erased, "Other Moderator"), ("Other Moderator", Erased)]);
    }

    [Theory]
    [InlineData(AuthEnums.Platform.Kick, AuthEnums.Platform.Twitch, true)]
    [InlineData(AuthEnums.Platform.Twitch, AuthEnums.Platform.Kick, false)]
    [InlineData(AuthEnums.Platform.Twitch, null, true)]
    [InlineData(AuthEnums.Platform.Kick, null, false)]
    public async Task An_action_known_only_by_account_names_the_person_of_its_own_platform(
        string channelPlatform,
        string? platform,
        bool isTheirs
    )
    {
        using SharedPlatformIdFixture people = await PeopleAsync(channelPlatform);
        Guid viewer = await KnowAsync(people, Viewer);
        ModerationHistoryEntry entry = History(viewer, Viewer, "ban", null, Person);
        entry.Provider = platform;
        people.Db.Add(entry);

        await EraseAsync(people);

        ModerationHistoryEntry kept = await people.Db.ModerationHistoryEntries.SingleAsync();
        (kept.ModeratorDisplayName, kept.ModeratorTwitchUserId)
            .Should()
            .Be(
                isTheirs switch
                {
                    true => (Erased, Erased),
                    false => (PersonName, Person),
                }
            );
    }

    private static MassBanBatch Batch(Guid by, string operatorName, string decidedBy) =>
        new()
        {
            OperatorUserId = by,
            OperatorDisplayName = operatorName,
            DecidedByDisplayName = decidedBy,
        };

    private static RaidWave Wave(string decidedBy, string releasedBy) =>
        new()
        {
            BroadcasterId = Channel,
            Provider = AuthEnums.Platform.Twitch,
            Trigger = RaidWaveTriggers.Burst,
            DecidedBy = decidedBy,
            Members =
            [
                new()
                {
                    PlatformUserId = Viewer,
                    Login = "viewer",
                    Mark = RaidWaveMarks.SameText,
                    SilencedAt = Struck,
                    ReleasedAt = Now,
                    ReleasedBy = releasedBy,
                },
            ],
        };

    [Fact]
    public async Task The_preview_counts_the_moderation_rows_the_erasure_reaches_and_a_second_one_finds_none()
    {
        using SharedPlatformIdFixture people = await PeopleAsync();
        Guid viewer = await KnowAsync(people, Viewer);
        SpamDetection flagged = Detection(Person);
        flagged.Outcome = SpamOutcome.Flag;
        people.Db.AddRange(
            Detection(Person),
            flagged,
            Line("struck", Person, Struck),
            Deletion("struck", people.TwitchPerson.ToString()),
            Line("normal", Person, null),
            History(viewer, Viewer, "ban", people.TwitchPerson, Person),
            Logged(
                ModerationActionRecord.RecordType,
                Owner,
                new ModerationActionData { TargetUserId = Person, Reason = Words }
            )
        );
        await people.Db.SaveChangesAsync();

        ErasurePreviewDto before = (
            await Service(people).PreviewErasureAsync(new(people.TwitchPerson, BroadcasterId: null))
        ).Value;
        await EraseAsync(people);
        ErasurePreviewDto after = (
            await Service(people).PreviewErasureAsync(new(people.TwitchPerson, BroadcasterId: null))
        ).Value;

        before
            .Categories.Where(category =>
                category.CategoryKey
                    is "gdpr_erasure_category_records"
                        or "gdpr_erasure_category_chat_messages"
            )
            .Select(category => (category.CategoryKey, category.RowCount))
            .Should()
            .BeEquivalentTo([
                ("gdpr_erasure_category_records", 5),
                ("gdpr_erasure_category_chat_messages", 2),
            ]);
        after.Categories.Should().BeEmpty();
    }
}
