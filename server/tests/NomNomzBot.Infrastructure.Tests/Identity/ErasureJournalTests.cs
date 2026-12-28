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

using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Infrastructure.EventStore;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>An erasure takes one person out of the event journal and leaves everyone else's entries as they were.</summary>
public sealed partial class ErasureJournalTests
{
    private const string TwitchChat =
        """{"Provider":"twitch","MessageId":"m1","UserId":"4242","UserDisplayName":"Twitch Person","UserLogin":"twitch_person","Message":"my secret words"}""";
    private const string RawRedemption =
        """{"id":"r1","user_id":"4242","user_login":"twitch_person","user_name":"Twitch Person","user_input":"my secret words","reward":{"id":"w1","title":"Hydrate"}}""";

    // The same number on Kick, and the login of the erased person as a plain word.
    private const string KickChat =
        """{"Provider":"kick","MessageId":"m2","UserId":"4242","UserDisplayName":"Kick Person","UserLogin":"kick_person","Message":"4242 times twitch_person"}""";

    // A price that is the same number as the id.
    private const string OtherRedemption =
        """{"RedemptionId":"r2","UserId":"777","UserDisplayName":"Other","RewardTitle":"Hydrate","Cost":4242,"UserInput":"4242"}""";

    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    private static ErasureService Service(SharedPlatformIdFixture people) =>
        people.Erasure(new FakeTimeProvider(new DateTimeOffset(Now)));

    private static RequestErasureRequest Erasure(Guid person) =>
        new(person, null, "self_service", "deployment");

    private static async Task AddAsync(
        AppDbContext db,
        long id,
        string payload,
        bool isSealed = false,
        string eventType = "ChatMessageReceivedEvent"
    )
    {
        db.EventJournals.Add(
            new()
            {
                Id = id,
                EventId = Guid.CreateVersion7(),
                BroadcasterId = SharedPlatformIdFixture.Channel,
                StreamPosition = id,
                EventType = eventType,
                EventVersion = 1,
                Source = "domain",
                Payload = payload,
                PayloadIsEncrypted = isSealed,
                Metadata = "{}",
                OccurredAt = Now,
                RecordedAt = Now,
            }
        );
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    private static Task<List<string>> PayloadsAsync(AppDbContext db) =>
        db
            .EventJournals.AsNoTracking()
            .OrderBy(row => row.Id)
            .Select(row => row.Payload)
            .ToListAsync();

    private static async Task SeedAsync(SharedPlatformIdFixture people)
    {
        await people.SeedKickPersonAsync();
        string[] payloads = [TwitchChat, RawRedemption, KickChat, OtherRedemption];
        for (int index = 0; index < payloads.Length; index++)
            await AddAsync(people.Db, index + 1, payloads[index]);
    }

    [Fact]
    public async Task Erasing_one_of_two_leaves_nothing_of_the_first_and_all_of_the_second()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        await SeedAsync(people);

        Result<ErasureRequestDto> erased = await Service(people)
            .RequestErasureAsync(Erasure(people.TwitchPerson));

        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        List<string> payloads = await PayloadsAsync(people.Db);
        foreach (string payload in payloads.Take(2))
        {
            payload.Should().NotContainAny("4242", "twitch_person", "Twitch Person", "secret");
            JObject.Parse(payload).Value<bool>("Erased").Should().BeTrue();
        }
        JObject.Parse(payloads[0]).Value<string>("MessageId").Should().Be("m1");
        JObject.Parse(payloads[1]).SelectToken("reward.id")?.Value<string>().Should().Be("w1");
        payloads.Skip(2).Should().Equal(KickChat, OtherRedemption);
    }

    [Fact]
    public async Task A_second_run_changes_nothing_and_the_preview_counts_what_the_first_one_cleans()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        await SeedAsync(people);
        ErasureService erasure = Service(people);

        Result<ErasurePreviewDto> preview = await erasure.PreviewErasureAsync(
            new(people.TwitchPerson, null)
        );
        List<string> untouched = await PayloadsAsync(people.Db);
        await erasure.RequestErasureAsync(Erasure(people.TwitchPerson));
        List<string> once = await PayloadsAsync(people.Db);
        Result<ErasureRequestDto> second = await erasure.RequestErasureAsync(
            Erasure(people.TwitchPerson)
        );

        preview
            .Value.Categories.Should()
            .Contain(new ErasurePreviewCategoryDto("gdpr_erasure_category_event_log", 2));
        untouched.Should().Equal(TwitchChat, RawRedemption, KickChat, OtherRedemption);
        second.IsSuccess.Should().BeTrue(second.ErrorMessage);
        (await PayloadsAsync(people.Db)).Should().Equal(once);
    }

    [Fact]
    public async Task A_run_that_stopped_halfway_still_knows_the_old_name_when_it_goes_on()
    {
        const string reply =
            """{"UserId":"777","Message":"@old_name so true","ReplyParentUserLogin":"old_name","ReplyParentMessageBody":"mine"}""";
        const string cleaned =
            """{"UserId":"777","Message":"@old_name so true","ReplyParentUserLogin":"","ReplyParentMessageBody":""}""";
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        AppDbContext db = people.Db;
        await AddAsync(db, 1, reply);
        await AddAsync(db, 2, """{"UserId":"4242","UserLogin":"old_name","Message":"mine"}""");
        // In the second part of the log: reading it stops the first run after the first part was saved.
        await AddAsync(db, 6_000, "sealed", isSealed: true);
        await AddAsync(db, 6_001, reply);
        IEventPayloadProtector broken = Substitute.For<IEventPayloadProtector>();
        broken
            .UnprotectAsync(Arg.Any<EventRecord>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TimeoutException());
        User person = await db.Users.SingleAsync(user => user.Id == people.TwitchPerson);
        JournalPersonRows journal = await JournalPersonRows.LoadAsync(
            db,
            person,
            await PersonAccount.AllOfAsync(db, person, CancellationToken.None),
            broken,
            ownKeys: [],
            CancellationToken.None
        );

        Func<Task> firstRun = () => journal.EraseAsync(from: 0, CancellationToken.None);

        await firstRun.Should().ThrowAsync<TimeoutException>();
        db.ChangeTracker.Clear();
        List<string> halfway = await PayloadsAsync(db);
        halfway[0].Should().Be(cleaned);
        halfway[3].Should().Be(reply, "the first run did not get there");

        Result<ErasureRequestDto> erased = await Service(people)
            .RequestErasureAsync(Erasure(people.TwitchPerson));

        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        List<string> payloads = await PayloadsAsync(db);
        payloads[0].Should().Be(cleaned);
        payloads[1].Should().NotContainAny("4242", "old_name", "mine");
        payloads[3].Should().Be(cleaned);
    }

    /// <summary>Tells when the first lease was refused.</summary>
    private sealed class RefusalTellingRunOnceGuard : IRunOnceGuard
    {
        private readonly SharedFakeRunOnceGuard _guard = new();
        private readonly TaskCompletionSource _firstRefusal = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        public Task FirstRefusal => _firstRefusal.Task;

        public async Task<IAsyncDisposable?> TryAcquireAsync(
            string resourceName,
            TimeSpan ttl,
            CancellationToken cancellationToken = default
        )
        {
            IAsyncDisposable? lease = await _guard.TryAcquireAsync(
                resourceName,
                ttl,
                cancellationToken
            );
            if (lease is null)
                _firstRefusal.TrySetResult();
            return lease;
        }
    }

    [Fact]
    public async Task An_erasure_clears_the_profile_only_after_the_running_projection_has_ended()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        RefusalTellingRunOnceGuard guard = new();
        people.RunOnceGuard = guard;
        people.Db.ProjectionCheckpoints.Add(
            new()
            {
                ProjectionName = "chat-message",
                BroadcasterId = SharedPlatformIdFixture.Channel,
                Status = "running",
                UpdatedAt = Now,
            }
        );
        await people.Db.SaveChangesAsync();
        IAsyncDisposable run =
            await guard.TryAcquireAsync(
                ProjectionRunner.LeaseKey("chat-message", SharedPlatformIdFixture.Channel),
                TimeSpan.FromMinutes(1)
            ) ?? throw new InvalidOperationException("The test holds the first lease.");

        Task<Result<ErasureRequestDto>> erasing = people
            .Erasure(TimeProvider.System)
            .RequestErasureAsync(Erasure(people.TwitchPerson));
        await guard.FirstRefusal.WaitAsync(TimeSpan.FromSeconds(30));
        await people.AssertTwitchPersonUnchangedAsync();
        await run.DisposeAsync();
        Result<ErasureRequestDto> erased = await erasing.WaitAsync(TimeSpan.FromSeconds(30));

        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        User person = await people
            .Db.Users.AsNoTracking()
            .SingleAsync(user => user.Id == people.TwitchPerson);
        person.IsAnonymized.Should().BeTrue();
    }

    [Fact]
    public async Task A_login_that_someone_else_holds_now_no_longer_tells_who_is_quoted()
    {
        const string reply =
            """{"UserId":"888","Message":"so true","ReplyParentUserLogin":"twitch_person","ReplyParentMessageBody":"words of the new owner"}""";
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        await people.Users.GetOrCreateAsync("777", "login_taker", "Login Taker");
        int renamed = await people
            .Db.UserIdentities.Where(identity => identity.ProviderUserId == "777")
            .ExecuteUpdateAsync(update =>
                update.SetProperty(identity => identity.ProviderUsername, "Twitch_Person")
            );
        await AddAsync(people.Db, id: 1, reply);
        await AddAsync(people.Db, id: 2, TwitchChat);

        Result<ErasureRequestDto> erased = await Service(people)
            .RequestErasureAsync(Erasure(people.TwitchPerson));

        renamed.Should().Be(1);
        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        List<string> payloads = await PayloadsAsync(people.Db);
        payloads[0].Should().Be(reply);
        payloads[1].Should().NotContainAny("4242", "twitch_person", "Twitch Person", "secret");
    }

    [Theory]
    // The same login on Kick, a login inside a longer word, a handle that starts with it, a command, an emote.
    [InlineData(
        """{"Provider":"kick","UserId":"999","UserLogin":"twitch_person","Message":"hi"}"""
    )]
    [InlineData("""{"UserId":"777","Message":"@twitch_person_fan and twitch_persons"}""")]
    [InlineData("""{"Provider":"youtube","UserId":"UC7","Message":"hi @twitch_person-two"}""")]
    [InlineData("""{"UserId":"777","CommandName":"twitch_person","Arguments":"twitch_person"}""")]
    [InlineData("""{"UserId":"777","Fragments":[{"Type":"emote","Text":"twitch_person"}]}""")]
    [InlineData("""{"UserId":"777","LinkUrl":"https://example.com/twitch_person/4242"}""")]
    // A plain mention, a game with the same number, a name without an id.
    [InlineData("""{"UserId":"777","Message":"hi @twitch_person, 4242 and twitch_person"}""")]
    [InlineData("""{"UserId":"777","GameId":"4242","Message":"hi"}""")]
    [InlineData("""{"UserId":"777","Message":"hi","ReplyThreadUserName":"Twitch Person"}""")]
    // The id tells that the quoted one is somebody else; without a login nothing tells who it is.
    [InlineData(
        """{"UserId":"777","Message":"yes","ReplyParentUserId":"888","ReplyParentUserLogin":"twitch_person","ReplyParentMessageBody":"theirs"}"""
    )]
    [InlineData(
        """{"UserId":"777","Message":"yes","ReplyParentUserName":"Twitch Person","ReplyParentMessageBody":"theirs"}"""
    )]
    [InlineData(
        """{"Provider":"kick","UserId":"777","Message":"yes","ReplyParentUserLogin":"twitch_person","ReplyParentMessageBody":"theirs"}"""
    )]
    public void The_entry_of_someone_else_stays_as_it_is(string payload) =>
        EraserOfTwitchPerson().Erase(payload).Should().BeNull();

    [Theory]
    [InlineData(
        """{"UserId":"777","Fragments":[{"Type":"emote","Text":"samHype","EmoteId":"e1","EmoteOwnerId":"4242","EmoteFormats":["static"]}]}""",
        """{"UserId":"777","Fragments":[{"Type":"emote","Text":"samHype","EmoteId":"e1","EmoteOwnerId":"","EmoteFormats":["static"]}]}"""
    )]
    [InlineData(
        """{"RecipientUserId":"777","RecipientDisplayName":"Other","GifterUserId":"4242","GifterDisplayName":"Twitch Person","Tier":"1000"}""",
        """{"RecipientUserId":"777","RecipientDisplayName":"Other","GifterUserId":"","GifterDisplayName":"","Tier":"1000","Erased":true}"""
    )]
    [InlineData(
        """{"UserId":"777","Message":"@twitch_person said yes","ReplyParentMessageId":"m1","ReplyParentUserName":"Twitch Person","ReplyParentUserLogin":"twitch_person","ReplyParentMessageBody":"yes"}""",
        """{"UserId":"777","Message":"@twitch_person said yes","ReplyParentMessageId":"m1","ReplyParentUserName":"","ReplyParentUserLogin":"","ReplyParentMessageBody":""}"""
    )]
    // Proven by the id, also under a login that nobody knows.
    [InlineData(
        """{"UserId":"777","Message":"@older said yes","ReplyParentUserId":"4242","ReplyParentUserLogin":"older","ReplyParentMessageBody":"yes"}""",
        """{"UserId":"777","Message":"@older said yes","ReplyParentUserId":"","ReplyParentUserLogin":"","ReplyParentMessageBody":""}"""
    )]
    // The raw shape of a reply, as Twitch sends it.
    [InlineData(
        """{"chatter_user_id":"777","message":{"text":"@older yes"},"reply":{"parent_message_id":"m1","parent_message_body":"yes","parent_user_id":"4242","parent_user_login":"older","thread_user_id":"888","thread_user_login":"starter"}}""",
        """{"chatter_user_id":"777","message":{"text":"@older yes"},"reply":{"parent_message_id":"m1","parent_message_body":"","parent_user_id":"","parent_user_login":"","thread_user_id":"888","thread_user_login":"starter"}}"""
    )]
    // An anonymous cheer in the channel of the person.
    [InlineData(
        """{"TwitchBroadcasterId":"4242","IsAnonymous":true,"Bits":100,"Message":"for the team"}""",
        """{"TwitchBroadcasterId":"","IsAnonymous":true,"Bits":100,"Message":"for the team"}"""
    )]
    [InlineData(
        """{"UserId":"777","Fragments":[{"Type":"mention","Text":"@twitch_person","MentionUserId":"4242","MentionUserLogin":"twitch_person"}]}""",
        """{"UserId":"777","Fragments":[{"Type":"mention","Text":"@twitch_person","MentionUserId":"","MentionUserLogin":""}]}"""
    )]
    // The reason is what the moderator wrote.
    [InlineData(
        """{"TargetUserId":"4242","TargetDisplayName":"Twitch Person","ModeratorUserId":"777","ModeratorDisplayName":"Mod","Reason":"shouting"}""",
        """{"TargetUserId":"","TargetDisplayName":"","ModeratorUserId":"777","ModeratorDisplayName":"Mod","Reason":"shouting","Erased":true}"""
    )]
    [InlineData(
        """{"TargetUserId":"777","TargetDisplayName":"Other","ModeratorUserId":"4242","ModeratorDisplayName":"Twitch Person","Reason":"shouting"}""",
        """{"TargetUserId":"777","TargetDisplayName":"Other","ModeratorUserId":"","ModeratorDisplayName":"","Reason":""}"""
    )]
    // A line of the person that quotes someone else.
    [InlineData(
        """{"UserId":"4242","UserLogin":"twitch_person","Message":"mine","ReplyParentUserLogin":"other","ReplyParentMessageBody":"theirs"}""",
        """{"UserId":"","UserLogin":"","Message":"","ReplyParentUserLogin":"other","ReplyParentMessageBody":"theirs","Erased":true}"""
    )]
    [InlineData(
        """{"from_user_id":"4242","from_user_login":"twitch_person","to_user_id":"777","to_user_login":"other","whisper":{"id":"w1","text":"mine"}}""",
        """{"from_user_id":"","from_user_login":"","to_user_id":"777","to_user_login":"other","whisper":{"id":"w1","text":""},"Erased":true}"""
    )]
    [InlineData(
        """{"AccountIds":["777","4242"],"Reason":"not allowed"}""",
        """{"AccountIds":["777",""],"Reason":"not allowed"}"""
    )]
    public void Only_the_person_goes_out_of_the_entry_of_someone_else(
        string payload,
        string expected
    ) => EraserOfTwitchPerson().Erase(payload).Should().Be(expected);

    [Fact]
    public void A_number_in_the_webhook_of_another_service_is_not_a_platform_id() =>
        new JournalPayloadEraser(
            TwitchPerson(Guid.CreateVersion7()),
            OnTwitch with
            {
                HoldsPlatformIds = false,
            }
        )
            .Erase("""{"user_id":"4242","message":"thanks"}""")
            .Should()
            .BeNull();

    private static JournalMoment OnTwitch { get; } =
        new(AuthEnums.Platform.Twitch, Now, HoldsPlatformIds: true);

    private static JournalPerson TwitchPerson(Guid userId) =>
        new(
            userId,
            [new PersonAccount(AuthEnums.Platform.Twitch, "4242", After: null, Until: null)],
            [
                new(AuthEnums.Platform.Twitch, "twitch_person"),
                new(AuthEnums.Platform.Twitch, "Twitch Person"),
            ]
        );

    private static JournalPayloadEraser EraserOfTwitchPerson() =>
        new(TwitchPerson(Guid.CreateVersion7()), OnTwitch);

    [Fact]
    public async Task An_entry_sealed_for_someone_else_stays_readable_when_the_operator_behind_it_is_erased()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid other = await people.SeedKickPersonAsync();
        AuthTestBuilder.RealTokenProtector(people.Db, out ISubjectKeyService keys);
        EventPayloadProtector protector = new(keys);
        Result<ProtectedPayload> written = await protector.ProtectAsync(
            new(
                Guid.CreateVersion7(),
                SharedPlatformIdFixture.Channel,
                "ChatMessageReceivedEvent",
                EventVersion: 1,
                Source: "domain",
                PayloadJson: """{"UserId":"777","Message":"thanks","ReplyParentUserLogin":"twitch_person","ReplyParentMessageBody":"mine"}""",
                MetadataJson: "{}",
                OccurredAt: Now,
                ActorUserId: other
            )
        );
        await AddAsync(people.Db, id: 1, written.Value.PayloadJson, isSealed: true);
        // The operator acted as the other person: the row names the operator, the key is the other person's.
        await people.Db.EventJournals.ExecuteUpdateAsync(update =>
            update
                .SetProperty(row => row.ActorUserId, people.TwitchPerson)
                .SetProperty(row => row.SubjectKeyId, written.Value.SubjectKeyId)
        );

        Result<ErasureRequestDto> erased = await Service(people)
            .RequestErasureAsync(Erasure(people.TwitchPerson));

        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        EventJournal kept = await people.Db.EventJournals.AsNoTracking().SingleAsync();
        kept.ActorUserId.Should().BeNull();
        kept.SubjectKeyId.Should().Be(written.Value.SubjectKeyId);
        Result<string> opened = await protector.UnprotectAsync(EventJournalService.Map(kept));
        opened
            .Value.Should()
            .Be(
                """{"UserId":"777","Message":"thanks","ReplyParentUserLogin":"","ReplyParentMessageBody":""}"""
            );
    }

    [Fact]
    public void No_event_type_keeps_the_person_in_a_field_that_names_people()
    {
        Guid userId = Guid.CreateVersion7();
        JournalPerson person = TwitchPerson(userId);
        List<string> left = [];
        int filled = 0;
        IEnumerable<Type> types = typeof(DomainEventBase)
            .Assembly.GetTypes()
            .Where(type => !type.IsAbstract && type.IsAssignableTo(typeof(DomainEventBase)));

        foreach (Type type in types)
        {
            JObject payload = [];
            foreach (string name in type.GetProperties().Select(property => property.Name))
                if (PersonId().IsMatch(name))
                    payload[name] = IsGuid(type, name) ? userId.ToString() : "4242";
                else if (PersonName().IsMatch(name))
                    payload[name] = "twitch_person";
            if (payload.Count == 0)
                continue;

            filled++;
            string written = payload.ToString(Formatting.None);
            string cleaned = new JournalPayloadEraser(person, OnTwitch).Erase(written) ?? written;
            if (Holds(cleaned, "4242", "twitch_person", userId.ToString()))
                left.Add($"{type.Name}: {cleaned}");
        }

        filled.Should().BeGreaterThan(50, "most event types name a person");
        left.Should().BeEmpty();
    }

    private static bool IsGuid(Type type, string property) =>
        type.GetProperty(property)?.PropertyType is { } kind
        && (kind == typeof(Guid) || kind == typeof(Guid?));

    private static bool Holds(string payload, params string[] marks) => marks.Any(payload.Contains);

    [GeneratedRegex("(User|Moderator)Id$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PersonId();

    [GeneratedRegex(
        "(DisplayName|Login|User[Nn]ame)$",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex PersonName();
}
