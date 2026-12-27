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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Trust.Services;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Trust;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Moderation;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// An erasure also removes the platform ids, unless the person still needs them: to reach their own channel, or to
/// stay hidden after an opt-out. What a moderator does while the person is gone still counts when they come back.
/// </summary>
public sealed class ErasureKeptIdsTests
{
    private const string Kick = AuthEnums.Platform.Kick;
    private const string Twitch = AuthEnums.Platform.Twitch;
    private const string Account = SharedPlatformIdFixture.SharedId;

    private static readonly Guid OwnChannel = SharedPlatformIdFixture.Channel;
    private static readonly Guid OtherChannel = Guid.Parse("0192a000-0000-7000-8000-0000000000f3");
    private static readonly DateTime Now = SharedPlatformIdFixture.Tomorrow;
    private static readonly DateTime Struck = Now.AddHours(-3);

    private static async Task<Guid> PersonAsync(SharedPlatformIdFixture people, string platform) =>
        platform switch
        {
            Twitch => people.TwitchPerson,
            _ => await people.SeedKickPersonAsync(),
        };

    private static Channel ChannelOf(Guid owner, Guid id, string platform, DateTime? deletedAt) =>
        new()
        {
            Id = id,
            OwnerUserId = owner,
            Name = "owned-channel",
            NameNormalized = "owned-channel",
            Provider = platform,
            ExternalChannelId = $"channel-{id}",
            DeletedAt = deletedAt,
        };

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

    private static async Task<Guid> ArriveAsync(SharedPlatformIdFixture people, string platform)
    {
        Result<UserDto> user = await people.Users.GetOrCreateAsync(
            Account,
            $"{platform}_person",
            "Back Again",
            platform
        );
        people.Db.ChangeTracker.Clear();
        return Guid.Parse(user.Value.Id);
    }

    private static async Task PurgeAsync(SharedPlatformIdFixture people, int daysLater)
    {
        await new ChannelPurgeService(
            people.Db,
            new([]),
            Substitute.For<IDeletedChannelPlanService>(),
            new FakeTimeProvider(new DateTimeOffset(Now.AddDays(daysLater))),
            NullLogger<ChannelPurgeService>.Instance
        ).PurgeDueAsync(CancellationToken.None);
        people.Db.ChangeTracker.Clear();
    }

    private static ModerationProjectionService Moderation(SharedPlatformIdFixture people)
    {
        IModerationService moderation = Substitute.For<IModerationService>();
        moderation
            .GetAutomodConfigAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success(
                    new Application.Moderation.Dtos.AutomodConfigDto(
                        new(false, []),
                        new(false, 0),
                        new(false, []),
                        new(false, 0)
                    )
                )
            );
        ITrustPolicyService trust = Substitute.For<ITrustPolicyService>();
        trust
            .GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(TrustScoreCalculator.DefaultPolicy);
        return new(
            people.Db,
            moderation,
            trust,
            people.Bus,
            new FakeTimeProvider(new DateTimeOffset(Now)),
            NullLogger<ModerationProjectionService>.Instance,
            new UserIdentityService(
                people.Db,
                Substitute.For<IServiceScopeFactory>(),
                TimeProvider.System,
                people.Bus
            )
        );
    }

    private static async Task ActAsync(
        SharedPlatformIdFixture people,
        string action,
        DateTime at,
        string platform
    )
    {
        Result applied = await Moderation(people)
            .ApplyActionAsync(OtherChannel, Account, action, at, subjectProvider: platform);
        applied.IsSuccess.Should().BeTrue(applied.ErrorMessage);
        people.Db.ChangeTracker.Clear();
    }

    private static Task<IReadOnlyDictionary<string, DateTime>> StrikesAsync(
        SharedPlatformIdFixture people,
        string platform
    ) =>
        UpheldStrikes.LastAsync(
            people.Db,
            OtherChannel,
            platform,
            [Account],
            CancellationToken.None
        );

    private static async Task<(string? TwitchId, List<UserIdentity> Accounts)> IdsOfAsync(
        SharedPlatformIdFixture people,
        Guid person
    ) =>
        (
            await people
                .Db.Users.Where(user => user.Id == person)
                .Select(user => user.TwitchUserId)
                .SingleAsync(),
            await people
                .Db.UserIdentities.IgnoreQueryFilters()
                .Where(row => row.UserId == person)
                .ToListAsync()
        );

    private static async Task ShouldHaveNoIdsAsync(SharedPlatformIdFixture people, Guid person)
    {
        (string? twitchId, List<UserIdentity> accounts) = await IdsOfAsync(people, person);
        twitchId.Should().BeNull();
        accounts.Should().BeEmpty();
    }

    private static async Task ShouldStillReachTheirUserAsync(
        SharedPlatformIdFixture people,
        Guid person,
        string platform
    )
    {
        (_, List<UserIdentity> accounts) = await IdsOfAsync(people, person);
        UserIdentity account = accounts.Should().ContainSingle().Subject;
        account.DeletedAt.Should().BeNull();
        account.IsPrimary.Should().BeTrue();
        account.ProviderUsername.Should().Be(PersonTableEraser.ErasedId);
        account.ProviderDisplayName.Should().BeNull();
        (await ArriveAsync(people, platform)).Should().Be(person);
    }

    [Fact]
    public async Task The_twitch_id_of_an_erased_person_goes_and_they_come_back_as_somebody_new()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();

        await EraseAsync(people, people.TwitchPerson);

        await ShouldHaveNoIdsAsync(people, people.TwitchPerson);
        (await ArriveAsync(people, Twitch)).Should().NotBe(people.TwitchPerson);
    }

    [Theory]
    [InlineData(Kick, null)]
    [InlineData(Kick, 29)]
    [InlineData(Twitch, null)]
    [InlineData(Twitch, 29)]
    public async Task An_owner_still_reaches_a_channel_that_exists_or_can_be_restored(
        string platform,
        int? deletedDaysAgo
    )
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid owner = await PersonAsync(people, platform);
        DateTime? deletedAt = deletedDaysAgo is { } days ? Now.AddDays(-days) : null;
        people.Db.Add(ChannelOf(owner, OwnChannel, platform, deletedAt));

        await EraseAsync(people, owner);

        await ShouldStillReachTheirUserAsync(people, owner, platform);
    }

    [Theory]
    [InlineData(Kick)]
    [InlineData(Twitch)]
    public async Task The_ids_of_an_owner_go_when_their_channel_can_no_longer_be_restored(
        string platform
    )
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid owner = await PersonAsync(people, platform);
        people.Db.Add(ChannelOf(owner, OwnChannel, platform, Now.AddDays(-31)));

        await EraseAsync(people, owner);

        await ShouldHaveNoIdsAsync(people, owner);
    }

    [Theory]
    [InlineData(Kick, true)]
    [InlineData(Kick, false)]
    [InlineData(Twitch, true)]
    [InlineData(Twitch, false)]
    public async Task A_person_who_opted_out_stays_hidden_after_an_erasure(
        string platform,
        bool isEverywhere
    )
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid person = await PersonAsync(people, platform);
        User user = await people.Db.Users.SingleAsync(row => row.Id == person);
        await people.Db.MarkAsync(user, isEverywhere ? null : OtherChannel, Struck);

        await EraseAsync(people, person);

        (await people.Db.HiddenFromBoardsAsync(OtherChannel))
            .HasAccount(platform, Account)
            .Should()
            .BeTrue();
        await ShouldStillReachTheirUserAsync(people, person, platform);
    }

    [Fact]
    public async Task An_opt_out_that_was_taken_back_keeps_no_ids()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        people.Db.Add(
            new LeaderboardOptOut
            {
                BroadcasterId = OtherChannel,
                ViewerUserId = people.TwitchPerson,
                ViewerTwitchUserId = Account,
                OptedOutAt = Struck,
                DeletedAt = Struck,
            }
        );

        await EraseAsync(people, people.TwitchPerson);

        await ShouldHaveNoIdsAsync(people, people.TwitchPerson);
    }

    [Fact]
    public async Task The_preview_after_the_erasure_of_an_owner_is_empty()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        people.Db.Add(ChannelOf(people.TwitchPerson, OwnChannel, Twitch, deletedAt: null));
        await EraseAsync(people, people.TwitchPerson);

        ErasurePreviewDto preview = (
            await Erasure(people).PreviewErasureAsync(new(people.TwitchPerson, BroadcasterId: null))
        ).Value;

        preview.Categories.Should().BeEmpty();
    }

    [Theory]
    [InlineData(Kick)]
    [InlineData(Twitch)]
    public async Task The_ids_of_an_erased_owner_go_with_their_last_channel(string platform)
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid owner = await PersonAsync(people, platform);
        people.Db.AddRange(
            ChannelOf(owner, OwnChannel, platform, Now.AddDays(-20)),
            ChannelOf(owner, OtherChannel, platform, Now.AddDays(-10))
        );
        await EraseAsync(people, owner);

        await PurgeAsync(people, daysLater: 11);
        (_, List<UserIdentity> withOneChannel) = await IdsOfAsync(people, owner);
        await PurgeAsync(people, daysLater: 21);

        (await people.Db.Channels.IgnoreQueryFilters().CountAsync()).Should().Be(0);
        withOneChannel.Should().ContainSingle().Which.DeletedAt.Should().BeNull();
        await ShouldHaveNoIdsAsync(people, owner);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_purge_leaves_the_ids_of_an_owner_who_uses_the_bot(bool isBackAfterErasure)
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        people.Db.Add(ChannelOf(people.TwitchPerson, OwnChannel, Twitch, Now.AddDays(-20)));
        await people.Db.SaveChangesAsync();
        if (isBackAfterErasure)
        {
            await EraseAsync(people, people.TwitchPerson);
            await ArriveAsync(people, Twitch);
        }

        await PurgeAsync(people, daysLater: 11);

        (await people.Db.Channels.IgnoreQueryFilters().AnyAsync()).Should().BeFalse();
        (string? twitchId, List<UserIdentity> accounts) = await IdsOfAsync(
            people,
            people.TwitchPerson
        );
        twitchId.Should().Be(Account);
        accounts.Should().ContainSingle().Which.ProviderUserId.Should().Be(Account);
    }

    [Fact]
    public async Task An_erased_owner_with_a_ban_keeps_it_after_the_purge()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        people.Db.AddRange(
            ChannelOf(people.TwitchPerson, OwnChannel, Twitch, Now.AddDays(-20)),
            ChannelOf(Guid.CreateVersion7(), OtherChannel, Twitch, deletedAt: null)
        );
        await people.Db.SaveChangesAsync();
        await ActAsync(people, ModerationHistoryEntryKinds.Ban, Struck, Twitch);
        await EraseAsync(people, people.TwitchPerson);

        await PurgeAsync(people, daysLater: 11);
        (string? twitchId, List<UserIdentity> accounts) = await IdsOfAsync(
            people,
            people.TwitchPerson
        );
        Guid back = await ArriveAsync(people, Twitch);

        twitchId.Should().BeNull();
        accounts.Should().ContainSingle().Which.DeletedAt.Should().NotBeNull();
        back.Should().NotBe(people.TwitchPerson);
        (await StrikesAsync(people, Twitch)).Should().ContainKey(Account);
        (await people.Db.UserModerationHistories.SingleAsync()).SubjectUserId.Should().Be(back);
    }

    [Theory]
    [InlineData(Kick)]
    [InlineData(Twitch)]
    public async Task An_opt_out_that_goes_with_its_channel_needs_the_ids_no_more(string platform)
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid person = await PersonAsync(people, platform);
        User user = await people.Db.Users.SingleAsync(row => row.Id == person);
        await people.Db.MarkAsync(user, OtherChannel, Struck);
        people.Db.Add(ChannelOf(Guid.CreateVersion7(), OtherChannel, platform, Now.AddDays(-20)));
        await EraseAsync(people, person);

        await PurgeAsync(people, daysLater: 11);

        await ShouldHaveNoIdsAsync(people, person);
    }

    [Theory]
    [InlineData(Kick)]
    [InlineData(Twitch)]
    public async Task What_a_moderator_does_while_the_person_is_gone_counts_when_they_come_back(
        string platform
    )
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid person = await PersonAsync(people, platform);
        people.Db.Add(ChannelOf(Guid.CreateVersion7(), OtherChannel, platform, deletedAt: null));
        await people.Db.SaveChangesAsync();
        await ActAsync(people, ModerationHistoryEntryKinds.Ban, Struck, platform);
        await EraseAsync(people, person);
        IReadOnlyDictionary<string, DateTime> whileGone = await StrikesAsync(people, platform);

        await ActAsync(people, ModerationHistoryEntryKinds.Unban, Struck.AddHours(1), platform);
        Guid back = await ArriveAsync(people, platform);
        IReadOnlyDictionary<string, DateTime> afterUnban = await StrikesAsync(people, platform);

        back.Should().NotBe(person);
        whileGone.Should().ContainKey(Account, "their first line back is judged by their strikes");
        afterUnban.Should().BeEmpty();
        (await people.Db.ModerationHistoryEntries.ToListAsync())
            .Should()
            .HaveCount(2)
            .And.OnlyContain(entry => entry.SubjectUserId == back);
    }

    [Theory]
    [InlineData(Kick)]
    [InlineData(Twitch)]
    public async Task A_rebuild_while_the_person_is_gone_keeps_their_history(string platform)
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid person = await PersonAsync(people, platform);
        people.Db.Add(ChannelOf(Guid.CreateVersion7(), OtherChannel, platform, deletedAt: null));
        await people.Db.SaveChangesAsync();
        await ModerationActionRecord.WriteAsync(
            people.Db,
            OtherChannel,
            ModerationHistoryEntryKinds.Ban,
            platform,
            Account,
            reason: null,
            durationSeconds: null,
            moderatorId: null,
            CancellationToken.None
        );
        await ActAsync(people, ModerationHistoryEntryKinds.Ban, Struck, platform);
        await EraseAsync(people, person);

        Result rebuilt = await Moderation(people).RebuildAsync(OtherChannel);
        people.Db.ChangeTracker.Clear();
        Guid back = await ArriveAsync(people, platform);

        rebuilt.IsSuccess.Should().BeTrue(rebuilt.ErrorMessage);
        UserModerationHistory history = await people.Db.UserModerationHistories.SingleAsync();
        (history.SubjectUserId, history.BanCount).Should().Be((back, 1));
        (await people.Db.UserTrustScores.SingleAsync()).SubjectUserId.Should().Be(back);
    }
}
