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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Identity;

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
        ArrivalService arrivals = new(db);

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
}
