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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// What an erasure leaves of the accounts of a person: nothing, or only the id while something is held against them.
/// </summary>
public sealed class ErasureAccountTests
{
    private static readonly DateTime Now = SharedPlatformIdFixture.Tomorrow;

    private static ModerationHistoryEntry Ban(Guid person, string platform) =>
        new()
        {
            BroadcasterId = SharedPlatformIdFixture.Channel,
            Provider = platform,
            SubjectUserId = person,
            SubjectTwitchUserId = SharedPlatformIdFixture.SharedId,
            ActionType = ModerationHistoryEntryKinds.Ban,
            ModeratorUserId = Guid.CreateVersion7(),
            OccurredAt = Now.AddDays(-2),
        };

    private static async Task<List<UserIdentity>> EraseAsync(
        SharedPlatformIdFixture people,
        Guid person
    )
    {
        await people.Db.SaveChangesAsync();
        Result<ErasureRequestDto> erased = await people
            .Erasure(new FakeTimeProvider(new DateTimeOffset(Now)))
            .RequestErasureAsync(new(person, null, "self_service", "deployment"));
        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        people.Db.ChangeTracker.Clear();
        return await people
            .Db.UserIdentities.IgnoreQueryFilters()
            .Where(row => row.UserId == person)
            .ToListAsync();
    }

    private static void ShouldBeTheIdAlone(List<UserIdentity> left, string platform)
    {
        UserIdentity mark = left.Should().ContainSingle().Subject;
        mark.Provider.Should().Be(platform);
        mark.ProviderUserId.Should().Be(SharedPlatformIdFixture.SharedId);
        mark.ProviderUsername.Should().Be(PersonTableEraser.ErasedId);
        mark.ProviderDisplayName.Should().BeNull();
        mark.ProviderAvatarUrl.Should().BeNull();
        mark.ConnectionId.Should().BeNull();
        mark.LastLoginAt.Should().BeNull();
        mark.IsPrimary.Should().BeFalse();
        mark.DeletedAt.Should().Be(Now);
    }

    [Fact]
    public async Task Of_the_account_of_a_banned_person_only_the_id_stays()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid banned = await people.SeedKickPersonAsync();
        people.Db.Add(Ban(banned, AuthEnums.Platform.Kick));

        List<UserIdentity> left = await EraseAsync(people, banned);

        ShouldBeTheIdAlone(left, AuthEnums.Platform.Kick);
    }

    [Fact]
    public async Task Of_the_account_of_a_person_with_a_clean_record_nothing_stays()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        Guid clean = await people.SeedKickPersonAsync();

        List<UserIdentity> left = await EraseAsync(people, clean);

        left.Should().BeEmpty();
    }

    [Fact]
    public async Task A_banned_person_the_bot_knows_only_by_their_twitch_id_leaves_that_id()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        await people
            .Db.UserIdentities.Where(row => row.UserId == people.TwitchPerson)
            .ExecuteDeleteAsync();
        people.Db.Add(Ban(people.TwitchPerson, AuthEnums.Platform.Twitch));

        List<UserIdentity> left = await EraseAsync(people, people.TwitchPerson);

        ShouldBeTheIdAlone(left, AuthEnums.Platform.Twitch);
    }
}
