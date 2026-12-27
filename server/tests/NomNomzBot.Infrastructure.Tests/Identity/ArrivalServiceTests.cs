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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

public sealed class ArrivalServiceTests
{
    [Theory]
    [InlineData("stream")]
    [InlineData("moderate")]
    [InlineData("watch")]
    public async Task An_answer_makes_the_person_known_and_gives_no_right(string intent)
    {
        await using AuthDbContext db = new(
            new DbContextOptionsBuilder<AuthDbContext>()
                .UseSqlite(AuthTestBuilder.SharedDatabase(Guid.NewGuid().ToString()))
                .Options
        );
        User person = new()
        {
            Platform = "kick",
            Username = "newcomer",
            UsernameNormalized = "newcomer",
            DisplayName = "Newcomer",
            Enabled = true,
        };
        db.Users.Add(person);
        await db.SaveChangesAsync();
        ArrivalService arrivals = new(db, TimeProvider.System);

        (await arrivals.GetAsync(person.Id)).Value.Known.Should().BeFalse();
        Result<ArrivalDto> answered = await arrivals.SetIntentAsync(person.Id, intent);

        answered
            .Value.Should()
            .BeEquivalentTo(
                new ArrivalDto(
                    Known: true,
                    intent,
                    Platform: "kick",
                    Login: "newcomer",
                    DisplayName: "Newcomer",
                    OwnChannelId: null,
                    Channels: []
                )
            );
        (await db.Channels.IgnoreQueryFilters().CountAsync()).Should().Be(0);
        (await db.ChannelModerators.IgnoreQueryFilters().CountAsync()).Should().Be(0);
        (await db.ChannelMemberships.IgnoreQueryFilters().CountAsync()).Should().Be(0);
        (await db.Users.SingleAsync()).IsPlatformPrincipal.Should().BeFalse();
    }

    [Theory]
    [InlineData("kick")]
    [InlineData("youtube")]
    public async Task A_role_given_to_a_person_shows_the_channel_to_them_and_not_to_their_namesake_on_Twitch(
        string platform
    )
    {
        await using AuthDbContext db = AuthTestBuilder.NewContext();
        User streamer = Person("twitch", "streamer");
        User helper = Person(platform, "crumb_tv");
        User namesake = Person("twitch", "crumb_tv");
        Channel channel = new()
        {
            OwnerUserId = streamer.Id,
            Name = "streamer",
            NameNormalized = "streamer",
            TwitchChannelId = "tw-streamer",
            Status = AuthEnums.ChannelStatus.Active,
            IsOnboarded = true,
            Enabled = true,
        };
        db.Users.AddRange(streamer, helper, namesake);
        db.Channels.Add(channel);
        await db.SaveChangesAsync();
        MembershipService memberships = new(
            db,
            new RoleResolver(
                db,
                TimeProvider.System,
                Substitute.For<IActAsMembershipOverlay>(),
                Substitute.For<IViewAsScope>()
            ),
            new RecordingEventBus(),
            TimeProvider.System
        );

        Result<ChannelMembershipDto> given = await memberships.SetManagementRoleAsync(
            channel.Id,
            helper.Id,
            ManagementRole.Moderator,
            MembershipSource.BotGrant,
            streamer.Id
        );

        given.IsSuccess.Should().BeTrue(given.ErrorMessage);
        ArrivalService arrivals = new(db, TimeProvider.System);
        ArrivalDto arrival = (await arrivals.GetAsync(helper.Id)).Value;
        arrival.Platform.Should().Be(platform);
        arrival
            .Channels.Should()
            .ContainSingle(row => row.Id == channel.Id && row.Role == "moderator");
        (await arrivals.GetAsync(namesake.Id)).Value.Channels.Should().BeEmpty();
    }

    private static User Person(string platform, string login) =>
        new()
        {
            Platform = platform,
            Username = login,
            UsernameNormalized = login,
            DisplayName = login,
            Enabled = true,
        };
}
