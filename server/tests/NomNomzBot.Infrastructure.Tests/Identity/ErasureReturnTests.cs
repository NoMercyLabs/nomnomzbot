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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Infrastructure.Content.Identity;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Moderation;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// An erasure is no way out of a ban: who comes back with the same account gets their block, strikes, trust and heat
/// back, and nobody else does.
/// </summary>
public sealed class ErasureReturnTests
{
    private const string Kick = AuthEnums.Platform.Kick;
    private const string YouTube = AuthEnums.Platform.YouTube;
    private const string Twitch = AuthEnums.Platform.Twitch;
    private const string Account = SharedPlatformIdFixture.SharedId;
    private const string SecondAccount = "second-account";

    private static readonly Guid KickChannel = SharedPlatformIdFixture.Channel;
    private static readonly Guid YouTubeChannel = Guid.Parse(
        "0192a000-0000-7000-8000-0000000000f2"
    );
    private static readonly DateTime Now = SharedPlatformIdFixture.Tomorrow;
    private static readonly DateTime Struck = Now.AddHours(-3);

    /// <summary>A Kick and a YouTube channel that belong to somebody the tests never erase.</summary>
    private static async Task<SharedPlatformIdFixture> PeopleAsync()
    {
        SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        people.Db.Channels.AddRange(
            ChannelOn(Kick, KickChannel),
            ChannelOn(YouTube, YouTubeChannel)
        );
        await people.Db.SaveChangesAsync();
        return people;
    }

    private static Channel ChannelOn(string platform, Guid id) =>
        new()
        {
            Id = id,
            OwnerUserId = Guid.CreateVersion7(),
            Name = platform,
            NameNormalized = platform,
            Provider = platform,
            ExternalChannelId = $"{platform}-owner",
        };

    private static async Task<Guid> ArriveAsync(
        SharedPlatformIdFixture people,
        string platform,
        string account
    )
    {
        Result<UserDto> user = await people.Users.GetOrCreateAsync(
            account,
            $"login_{account}",
            $"Name {account}",
            platform
        );
        people.Db.ChangeTracker.Clear();
        return Guid.Parse(user.Value.Id);
    }

    private static UserIdentityService Identities(SharedPlatformIdFixture people) =>
        new(people.Db, Substitute.For<IServiceScopeFactory>(), TimeProvider.System, people.Bus);

    private static async Task LinkAsync(
        SharedPlatformIdFixture people,
        Guid user,
        string platform,
        string account
    )
    {
        Result<UserIdentityDto> linked = await Identities(people)
            .LinkAsync(
                user,
                new(platform, account, $"login_{account}", $"Name {account}", null, null)
            );
        linked.IsSuccess.Should().BeTrue(linked.ErrorMessage);
        people.Db.ChangeTracker.Clear();
    }

    private static ErasureService Erasure(SharedPlatformIdFixture people) =>
        people.Erasure(new FakeTimeProvider(new DateTimeOffset(Now)));

    private static async Task EraseAsync(SharedPlatformIdFixture people, Guid person)
    {
        await people.Db.SaveChangesAsync();
        Result<ErasureRequestDto> erased = await Erasure(people)
            .RequestErasureAsync(new(person, null, "self_service", "deployment"));
        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        people.Db.ChangeTracker.Clear();
    }

    /// <summary>What the real sign-in says to this person.</summary>
    private static async Task<bool> IsRefusedAsync(SharedPlatformIdFixture people, Guid user)
    {
        Result<SessionTokensDto> session = await new SessionService(
            people.Db,
            Substitute.For<IJwtTokenService>(),
            Substitute.For<ISessionRevocationService>(),
            people.Bus,
            TimeProvider.System,
            NullLogger<SessionService>.Instance
        ).CreateSessionAsync(user, null, new("web", null, null));
        people.Db.ChangeTracker.Clear();
        return session.ErrorCode == "NETWORK_BLOCKED";
    }

    private static async Task<IReadOnlyDictionary<string, DateTime>> StrikesAsync(
        SharedPlatformIdFixture people
    ) =>
        await UpheldStrikes.LastAsync(
            people.Db,
            KickChannel,
            Kick,
            [Account],
            CancellationToken.None
        );

    private static NetworkBlock Block(Guid person, string account) =>
        new()
        {
            TargetUserId = person,
            TargetTwitchUserId = account,
            TargetDisplayName = "Blocked Person",
            Reason = "reason",
            Justification = "justification",
            AppliedByPrincipalId = Guid.CreateVersion7(),
            AppliedAt = Struck,
            ChannelCount = 3,
        };

    private static ModerationHistoryEntry Ban(Guid person, Guid channel, string account) =>
        new()
        {
            BroadcasterId = channel,
            SubjectUserId = person,
            SubjectTwitchUserId = account,
            Provider = channel == YouTubeChannel ? YouTube : Kick,
            ActionType = ModerationHistoryEntryKinds.Ban,
            ModeratorUserId = Guid.CreateVersion7(),
            ModeratorTwitchUserId = "moderator",
            OccurredAt = Struck,
        };

    private static UserTrustScore Trust(
        Guid person,
        decimal trust,
        decimal heat,
        DateTime heatAt
    ) =>
        new()
        {
            BroadcasterId = KickChannel,
            SubjectUserId = person,
            SubjectTwitchUserId = Account,
            TrustScore = trust,
            HeatScore = heat,
            LastHeatEventAt = heatAt,
            ComputedAt = Struck,
        };

    private static UserModerationHistory Rollup(
        Guid person,
        int bans,
        string lastAction,
        DateTime lastActionAt,
        DateTime firstSeenAt
    ) =>
        new()
        {
            BroadcasterId = KickChannel,
            SubjectUserId = person,
            SubjectTwitchUserId = Account,
            TimeoutCount = bans + 1,
            BanCount = bans,
            WarningCount = bans + 2,
            MessagesDeletedCount = bans + 3,
            LastActionAt = lastActionAt,
            LastActionType = lastAction,
            FirstSeenAt = firstSeenAt,
        };

    private static ModerationEscalationState Escalation(
        Guid person,
        int offenses,
        DateTime windowStartedAt,
        DateTime lastOffenseAt
    ) =>
        new()
        {
            BroadcasterId = KickChannel,
            SubjectUserId = person,
            SubjectTwitchUserId = Account,
            OffenseCount = offenses,
            WindowStartedAt = windowStartedAt,
            LastOffenseAt = lastOffenseAt,
        };

    [Fact]
    public async Task A_blocked_person_who_erases_and_comes_back_is_still_blocked_with_all_that_was_held_against_them()
    {
        using SharedPlatformIdFixture people = await PeopleAsync();
        Guid person = await ArriveAsync(people, Kick, Account);
        people.Db.AddRange(
            Block(person, Account),
            Ban(person, KickChannel, Account),
            Trust(person, trust: 10, heat: 80, Struck),
            Rollup(person, bans: 2, "ban", Struck, Struck),
            Escalation(person, offenses: 4, Struck, Struck),
            new NetworkNukeBatch
            {
                OriginBroadcasterId = KickChannel,
                TargetUserId = person,
                TargetTwitchUserId = Account,
            },
            new ViewerReport
            {
                BroadcasterId = KickChannel,
                ReportedUserId = person,
                ReportedTwitchUserId = Account,
                Reason = "reason",
            }
        );
        await EraseAsync(people, person);

        Guid back = await ArriveAsync(people, Kick, Account);

        back.Should().NotBe(person, "the erased profile does not come back");
        (await IsRefusedAsync(people, back)).Should().BeTrue();
        (await StrikesAsync(people)).Should().ContainKey(Account).WhoseValue.Should().Be(Struck);
        (await people.Db.ModerationHistoryEntries.SingleAsync()).SubjectUserId.Should().Be(back);
        UserTrustScore trust = await people.Db.UserTrustScores.SingleAsync();
        (trust.SubjectUserId, trust.TrustScore, trust.HeatScore).Should().Be((back, 10m, 80m));
        UserModerationHistory rollup = await people.Db.UserModerationHistories.SingleAsync();
        (rollup.SubjectUserId, rollup.BanCount).Should().Be((back, 2));
        ModerationEscalationState state = await people.Db.ModerationEscalationStates.SingleAsync();
        (state.SubjectUserId, state.OffenseCount).Should().Be((back, 4));
        (await people.Db.NetworkNukeBatches.SingleAsync()).TargetUserId.Should().Be(back);
        (await people.Db.ViewerReports.SingleAsync()).ReportedUserId.Should().Be(back);
    }

    [Theory]
    [InlineData(Kick, Account, YouTube, SecondAccount)]
    [InlineData(YouTube, SecondAccount, Kick, Account)]
    public async Task A_block_follows_every_account_the_person_had(
        string first,
        string firstAccount,
        string second,
        string secondAccount
    )
    {
        using SharedPlatformIdFixture people = await PeopleAsync();
        Guid person = await ArriveAsync(people, Kick, Account);
        await LinkAsync(people, person, YouTube, SecondAccount);
        people.Db.Add(Block(person, Account));
        await EraseAsync(people, person);

        Guid back = await ArriveAsync(people, first, firstAccount);
        Guid other = await ArriveAsync(people, second, secondAccount);

        other.Should().NotBe(back);
        (await IsRefusedAsync(people, back)).Should().BeTrue();
        (await IsRefusedAsync(people, other)).Should().BeTrue();
        List<NetworkBlock> blocks = await people.Db.NetworkBlocks.ToListAsync();
        blocks.Select(block => block.TargetUserId).Should().BeEquivalentTo([back, other]);
        blocks.Should().OnlyContain(block => block.AppliedAt == Struck && block.ChannelCount == 3);
    }

    [Fact]
    public async Task A_person_who_is_back_on_one_account_stays_blocked_when_the_other_account_comes_back_too()
    {
        using SharedPlatformIdFixture people = await PeopleAsync();
        await LinkAsync(people, people.TwitchPerson, Kick, SecondAccount);
        people.Db.Add(Block(people.TwitchPerson, Account));
        await EraseAsync(people, people.TwitchPerson);

        Guid onTwitch = await ArriveAsync(people, Twitch, Account);
        Guid onKick = await ArriveAsync(people, Kick, SecondAccount);

        (await IsRefusedAsync(people, onTwitch)).Should().BeTrue();
        (await IsRefusedAsync(people, onKick)).Should().BeTrue();
    }

    [Fact]
    public async Task Linking_the_other_account_back_leaves_one_block()
    {
        using SharedPlatformIdFixture people = await PeopleAsync();
        Guid person = await ArriveAsync(people, Kick, Account);
        await LinkAsync(people, person, YouTube, SecondAccount);
        people.Db.Add(Block(person, Account));
        await EraseAsync(people, person);

        Guid back = await ArriveAsync(people, Kick, Account);
        await LinkAsync(people, back, YouTube, SecondAccount);

        (await people.Db.NetworkBlocks.SingleAsync()).TargetUserId.Should().Be(back);
    }

    [Fact]
    public async Task A_namesake_on_another_platform_gets_nothing()
    {
        using SharedPlatformIdFixture people = await PeopleAsync();
        Guid person = await ArriveAsync(people, Kick, Account);
        people.Db.AddRange(Block(person, Account), Ban(person, KickChannel, Account));
        await EraseAsync(people, person);

        Guid namesake = await ArriveAsync(people, YouTube, Account);

        (await IsRefusedAsync(people, namesake)).Should().BeFalse();
        (await people.Db.ModerationHistoryEntries.SingleAsync()).SubjectUserId.Should().Be(person);
    }

    [Fact]
    public async Task Two_accounts_with_one_number_each_get_back_what_happened_on_their_own_platform()
    {
        using SharedPlatformIdFixture people = await PeopleAsync();
        Guid person = await ArriveAsync(people, Kick, Account);
        await LinkAsync(people, person, YouTube, Account);
        people.Db.AddRange(Ban(person, KickChannel, Account), Ban(person, YouTubeChannel, Account));
        await EraseAsync(people, person);

        Guid onYouTube = await ArriveAsync(people, YouTube, Account);
        Dictionary<Guid, Guid> afterYouTube = await SubjectsAsync(people);
        Guid onKick = await ArriveAsync(people, Kick, Account);

        afterYouTube[YouTubeChannel].Should().Be(onYouTube);
        afterYouTube[KickChannel].Should().Be(person);
        (await SubjectsAsync(people))[KickChannel].Should().Be(onKick);
    }

    private static Task<Dictionary<Guid, Guid>> SubjectsAsync(SharedPlatformIdFixture people) =>
        people
            .Db.ModerationHistoryEntries.AsNoTracking()
            .ToDictionaryAsync(entry => entry.BroadcasterId, entry => entry.SubjectUserId);

    [Fact]
    public async Task The_next_holder_of_an_account_the_person_gave_up_before_gets_nothing()
    {
        using SharedPlatformIdFixture people = await PeopleAsync();
        Guid person = await ArriveAsync(people, Kick, Account);
        await LinkAsync(people, person, YouTube, SecondAccount);
        Guid link = await people
            .Db.UserIdentities.Where(row => row.Provider == YouTube)
            .Select(row => row.Id)
            .SingleAsync();
        // What the soft delete of an unlink leaves; the fixture's context has no interceptor.
        await people
            .Db.UserIdentities.Where(row => row.Id == link)
            .ExecuteUpdateAsync(row => row.SetProperty(identity => identity.DeletedAt, Struck));
        people.Db.AddRange(Block(person, Account), Ban(person, YouTubeChannel, SecondAccount));
        await EraseAsync(people, person);

        Guid nextHolder = await ArriveAsync(people, YouTube, SecondAccount);

        (await IsRefusedAsync(people, nextHolder)).Should().BeFalse();
        (await people.Db.ModerationHistoryEntries.SingleAsync()).SubjectUserId.Should().Be(person);
    }

    [Fact]
    public async Task A_second_erasure_finds_nothing_and_keeps_the_way_back()
    {
        using SharedPlatformIdFixture people = await PeopleAsync();
        Guid person = await ArriveAsync(people, Kick, Account);
        people.Db.Add(Block(person, Account));
        await EraseAsync(people, person);

        ErasurePreviewDto preview = (
            await Erasure(people).PreviewErasureAsync(new(person, BroadcasterId: null))
        ).Value;
        await EraseAsync(people, person);
        Guid back = await ArriveAsync(people, Kick, Account);

        preview.Categories.Should().BeEmpty();
        (await IsRefusedAsync(people, back)).Should().BeTrue();
    }

    [Fact]
    public async Task A_person_who_erases_again_after_coming_back_is_blocked_again()
    {
        using SharedPlatformIdFixture people = await PeopleAsync();
        Guid person = await ArriveAsync(people, Kick, Account);
        people.Db.AddRange(Block(person, Account), Ban(person, KickChannel, Account));
        await EraseAsync(people, person);
        Guid back = await ArriveAsync(people, Kick, Account);
        await EraseAsync(people, back);

        Guid backAgain = await ArriveAsync(people, Kick, Account);

        backAgain.Should().NotBe(back);
        (await IsRefusedAsync(people, backAgain)).Should().BeTrue();
        (await people.Db.ModerationHistoryEntries.SingleAsync())
            .SubjectUserId.Should()
            .Be(backAgain);
    }

    [Fact]
    public async Task Linking_an_erased_account_adds_its_record_to_the_record_of_the_person()
    {
        using SharedPlatformIdFixture people = await PeopleAsync();
        Guid old = await ArriveAsync(people, Kick, Account);
        people.Db.AddRange(
            Rollup(old, bans: 2, "ban", Struck, Struck.AddDays(-9)),
            Trust(old, trust: 10, heat: 5, Struck),
            Escalation(old, offenses: 1, Struck, Struck)
        );
        await EraseAsync(people, old);
        Guid person = await ArriveAsync(people, YouTube, SecondAccount);
        people.Db.AddRange(
            Rollup(person, bans: 1, "warn", Struck.AddHours(-1), Struck.AddDays(-2)),
            Trust(person, trust: 60, heat: 40, Struck.AddHours(-1)),
            Escalation(person, offenses: 3, Struck.AddHours(-2), Struck.AddHours(-1))
        );
        await people.Db.SaveChangesAsync();
        people.Db.ChangeTracker.Clear();

        await LinkAsync(people, person, Kick, Account);

        (await people.Db.UserModerationHistories.AsNoTracking().SingleAsync())
            .Should()
            .BeEquivalentTo(
                new
                {
                    SubjectUserId = person,
                    TimeoutCount = 5,
                    BanCount = 3,
                    WarningCount = 7,
                    MessagesDeletedCount = 9,
                    LastActionAt = (DateTime?)Struck,
                    LastActionType = "ban",
                    FirstSeenAt = (DateTime?)Struck.AddDays(-9),
                }
            );
        (await people.Db.UserTrustScores.AsNoTracking().SingleAsync())
            .Should()
            .BeEquivalentTo(
                new
                {
                    SubjectUserId = person,
                    TrustScore = 10m,
                    HeatScore = 40m,
                    LastHeatEventAt = (DateTime?)Struck,
                }
            );
        (await people.Db.ModerationEscalationStates.AsNoTracking().SingleAsync())
            .Should()
            .BeEquivalentTo(
                new
                {
                    SubjectUserId = person,
                    OffenseCount = 3,
                    WindowStartedAt = Struck,
                    LastOffenseAt = Struck,
                }
            );
    }

    [Fact]
    public async Task Two_erased_people_of_one_account_in_one_channel_become_one_record()
    {
        using SharedPlatformIdFixture people = await PeopleAsync();
        Guid first = await ArriveAsync(people, Kick, Account);
        people.Db.Add(Rollup(first, bans: 2, "ban", Struck, Struck));
        await EraseAsync(people, first);
        Guid second = await ArriveAsync(people, Kick, SecondAccount);
        // Two sign-ins at the same moment can leave two people with one account.
        await people
            .Db.UserIdentities.Where(row => row.UserId == second)
            .ExecuteUpdateAsync(row => row.SetProperty(live => live.ProviderUserId, Account));
        people.Db.Add(Rollup(second, bans: 1, "warn", Struck.AddHours(-1), Struck.AddDays(-1)));
        await EraseAsync(people, second);

        Guid back = await ArriveAsync(people, Kick, Account);

        UserModerationHistory record = await people.Db.UserModerationHistories.SingleAsync();
        (record.SubjectUserId, record.BanCount, record.LastActionType)
            .Should()
            .Be((back, 3, "ban"));
    }

    [Fact]
    public async Task A_person_the_moderator_list_brought_back_gets_their_block_from_the_backfill()
    {
        using SharedPlatformIdFixture people = await PeopleAsync();
        Guid person = await ArriveAsync(people, Kick, Account);
        await LinkAsync(people, person, Twitch, SecondAccount);
        people.Db.Add(Block(person, SecondAccount));
        await EraseAsync(people, person);
        User listed = new()
        {
            TwitchUserId = SecondAccount,
            Username = "listed",
            UsernameNormalized = "listed",
            DisplayName = "Listed",
        };
        people.Db.Add(listed);
        await people.Db.SaveChangesAsync();
        people.Db.ChangeTracker.Clear();

        await new TwitchIdentityBackfillSeeder(people.Db, TimeProvider.System).SeedAsync();
        await people.Db.SaveChangesAsync();

        (await IsRefusedAsync(people, listed.Id)).Should().BeTrue();
    }
}
