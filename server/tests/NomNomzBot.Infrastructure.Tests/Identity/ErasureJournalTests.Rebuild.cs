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
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Services;
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Analytics;
using NomNomzBot.Infrastructure.EventStore;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Rewards;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

public sealed partial class ErasureJournalTests
{
    private static readonly (string EventType, string Payload)[] ReadModelEntries =
    [
        (
            "ChatMessageReceivedEvent",
            """{"Provider":"twitch","MessageId":"m1","UserId":"4242","UserDisplayName":"Twitch Person","UserLogin":"twitch_person","Message":"my secret words","Fragments":[],"Badges":[]}"""
        ),
        (
            "ChatMessageReceivedEvent",
            """{"Provider":"twitch","MessageId":"m2","UserId":"777","UserDisplayName":"Other","UserLogin":"other","Message":"keep me","Fragments":[],"Badges":[]}"""
        ),
        (
            "RewardRedeemedEvent",
            """{"RedemptionId":"r1","RewardId":"w1","RewardTitle":"Hydrate","UserId":"4242","UserDisplayName":"Twitch Person","Cost":100,"UserInput":"my secret words"}"""
        ),
        (
            "RewardRedeemedEvent",
            """{"RedemptionId":"r2","RewardId":"w1","RewardTitle":"Hydrate","UserId":"777","UserDisplayName":"Other","Cost":100,"UserInput":"keep me"}"""
        ),
        (
            "UnbanRequestCreatedEvent",
            """{"RequestId":"u1","UserId":"4242","UserLogin":"twitch_person","Text":"my secret words"}"""
        ),
        (
            "UnbanRequestCreatedEvent",
            """{"RequestId":"u2","UserId":"777","UserLogin":"other","Text":"keep me"}"""
        ),
    ];

    private static ProjectionRunner Projections(AppDbContext db, out IReadOnlyList<string> names)
    {
        AuthTestBuilder.RealTokenProtector(db, out ISubjectKeyService keys);
        IProjection[] projections =
        [
            new ChatMessageProjection(db),
            new TwitchChannelEventLogProjection(db),
            new RewardRedemptionProjection(db),
            new UnbanAppealProjection(db),
        ];
        names = [.. projections.Select(projection => projection.Name)];
        EventJournalService journal = new(
            db,
            new TenantSequenceAllocator(db),
            new UnitOfWork(db),
            TimeProvider.System,
            new EventPayloadProtector(keys),
            Substitute.For<ICurrentUserService>()
        );
        return new(
            projections,
            journal,
            new EventUpcasterRegistry([]),
            db,
            TimeProvider.System,
            new SharedFakeRunOnceGuard()
        );
    }

    [Theory]
    [InlineData(false)]
    // A box that builds its read models new from the journal.
    [InlineData(true)]
    public async Task A_rebuild_after_an_erasure_makes_no_row_about_the_person(bool startsEmpty)
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        AppDbContext db = people.Db;
        for (int index = 0; index < ReadModelEntries.Length; index++)
            await AddAsync(
                db,
                index + 1,
                ReadModelEntries[index].Payload,
                eventType: ReadModelEntries[index].EventType
            );
        ProjectionRunner runner = Projections(db, out IReadOnlyList<string> names);
        foreach (string name in names)
        {
            Result<long> folded = await runner.RunOnceAsync(name, SharedPlatformIdFixture.Channel);
            folded.IsSuccess.Should().BeTrue(folded.ErrorMessage);
        }
        (await db.Redemptions.IgnoreQueryFilters().CountAsync()).Should().Be(2);
        (await db.UnbanAppeals.IgnoreQueryFilters().CountAsync()).Should().Be(2);

        Result<ErasureRequestDto> erased = await Service(people)
            .RequestErasureAsync(Erasure(people.TwitchPerson));
        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        db.ChangeTracker.Clear();
        if (startsEmpty)
        {
            await db.ChatMessages.IgnoreQueryFilters().ExecuteDeleteAsync();
            await db.ChannelEvents.IgnoreQueryFilters().ExecuteDeleteAsync();
            await db.Redemptions.IgnoreQueryFilters().ExecuteDeleteAsync();
        }
        foreach (string name in names)
        {
            Result<long> rebuilt = await runner.RebuildAsync(name, SharedPlatformIdFixture.Channel);
            rebuilt.IsSuccess.Should().BeTrue(rebuilt.ErrorMessage);
        }

        (await db.ChatMessages.IgnoreQueryFilters().Select(row => row.Id).ToListAsync())
            .Should()
            .Equal("m2");
        (await db.Redemptions.IgnoreQueryFilters().Select(row => row.RedemptionId).ToListAsync())
            .Should()
            .Equal("r2");
        (
            await db
                .UnbanAppeals.IgnoreQueryFilters()
                .Select(row => row.TwitchRequestId)
                .ToListAsync()
        )
            .Should()
            .Equal("u2");
        List<string> log = await db
            .ChannelEvents.IgnoreQueryFilters()
            .AsNoTracking()
            .Select(row => row.Data ?? "")
            .ToListAsync();
        log.Should().HaveCount(4);
        foreach (string data in log)
            data.Should().NotContainAny("4242", "twitch_person", "Twitch Person", "secret");
        List<JObject> ofPerson =
        [
            .. log.Select(JObject.Parse).Where(data => data.Value<bool?>("erased") == true),
        ];
        ofPerson.Should().HaveCount(2);
        ofPerson.Should().OnlyContain(data => data.Value<bool?>("isAnonymous") == true);
    }

    [Fact]
    public async Task The_persons_own_sealed_entry_is_not_opened_by_a_second_sweep()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        AppDbContext db = people.Db;
        AuthTestBuilder.RealTokenProtector(db, out ISubjectKeyService keys);
        EventPayloadProtector protector = new(keys);
        Result<ProtectedPayload> written = await protector.ProtectAsync(
            new(
                Guid.CreateVersion7(),
                SharedPlatformIdFixture.Channel,
                "ChatMessageReceivedEvent",
                EventVersion: 1,
                Source: "domain",
                PayloadJson: TwitchChat,
                MetadataJson: "{}",
                OccurredAt: Now,
                ActorUserId: people.TwitchPerson
            )
        );
        await AddAsync(db, id: 1, written.Value.PayloadJson, isSealed: true);
        await db.EventJournals.ExecuteUpdateAsync(update =>
            update
                .SetProperty(row => row.ActorUserId, people.TwitchPerson)
                .SetProperty(row => row.SubjectKeyId, written.Value.SubjectKeyId)
        );
        User person = await db.Users.SingleAsync(user => user.Id == people.TwitchPerson);
        Result<IReadOnlyList<Guid>> ownKeys = await keys.ResolveSubjectKeysAsync(
            person.Id,
            ConsentService.ComputeSubjectIdHash(person.Id),
            CancellationToken.None
        );
        JournalPersonRows journal = await JournalPersonRows.LoadAsync(
            db,
            person,
            await PersonAccount.AllOfAsync(db, person, CancellationToken.None),
            protector,
            ownKeys.Value,
            CancellationToken.None
        );

        await journal.EraseAsync(from: 0, CancellationToken.None);
        await journal.EraseAsync(from: 0, CancellationToken.None);

        EventJournal kept = await db.EventJournals.AsNoTracking().SingleAsync();
        kept.PayloadIsEncrypted.Should().BeTrue();
        kept.Payload.Should().Be(written.Value.PayloadJson);
        kept.ActorUserId.Should().BeNull();
    }

    [Fact]
    public void A_raw_Kick_payload_loses_the_person_whose_id_is_a_number()
    {
        const string payload =
            """{"message_id":"k1","broadcaster":{"user_id":900,"username":"host","channel_slug":"host"},"sender":{"user_id":4242,"username":"kick_person","channel_slug":"kick_person"},"content":"hello"}""";
        JournalPerson person = new(
            Guid.CreateVersion7(),
            [new PersonAccount(AuthEnums.Platform.Kick, "4242", After: null, Until: null)],
            [new(AuthEnums.Platform.Kick, "kick_person")]
        );

        string? cleaned = new JournalPayloadEraser(
            person,
            new(AuthEnums.Platform.Kick, Now, HoldsPlatformIds: true)
        ).Erase(payload);

        cleaned.Should().NotBeNull().And.NotContainAny("4242", "kick_person");
        JObject entry = JObject.Parse(cleaned);
        entry.SelectToken("sender.user_id")?.Value<long>().Should().Be(0);
        entry
            .SelectToken("broadcaster")
            ?.ToString(Newtonsoft.Json.Formatting.None)
            .Should()
            .Be("""{"user_id":900,"username":"host","channel_slug":"host"}""");
    }

    [Fact]
    public async Task A_number_in_the_data_of_a_streamers_own_service_stays()
    {
        const string data =
            """{"SourceName":"pulse","Fields":{"user_id":"4242"},"RawPayload":"{\"user_id\":4242}","IsTest":false}""";
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        await AddAsync(people.Db, id: 1, data, eventType: "CustomDataReceivedEvent");

        Result<ErasureRequestDto> erased = await Service(people)
            .RequestErasureAsync(Erasure(people.TwitchPerson));

        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        (await PayloadsAsync(people.Db)).Should().Equal(data);
    }

    [Fact]
    public async Task An_erasure_whose_caller_left_ends_as_failed_so_it_can_run_again()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        using CancellationTokenSource caller = new();
        IPersonLiveWork leaving = Substitute.For<IPersonLiveWork>();
        leaving.Table.Returns("Redemptions");
        leaving
            .StopAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                caller.Cancel();
                return Task.FromResult(0);
            });

        Result<ErasureRequestDto> erased = await people
            .Erasure(new FakeTimeProvider(new DateTimeOffset(Now)), leaving)
            .RequestErasureAsync(Erasure(people.TwitchPerson), caller.Token);

        erased.ErrorCode.Should().Be("ERASURE_FAILED");
        people.Db.ChangeTracker.Clear();
        (await people.Db.ErasureRequests.AsNoTracking().SingleAsync())
            .Status.Should()
            .Be(ErasureRequestStatus.Failed);
        await people.AssertTwitchPersonUnchangedAsync();
    }

    [Fact]
    public async Task A_replayed_event_without_an_id_makes_no_new_person()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();

        Result<UserDto> made = await people.Users.GetOrCreateAsync("", "", "");

        made.ErrorCode.Should().Be("VALIDATION_FAILED");
        (await people.Db.Users.AsNoTracking().Select(user => user.Id).ToListAsync())
            .Should()
            .Equal(people.TwitchPerson);
    }
}
