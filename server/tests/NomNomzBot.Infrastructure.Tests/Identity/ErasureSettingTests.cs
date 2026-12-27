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
using NomNomzBot.Application.Community;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Moderation;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>The ban marks and trust levels that a channel keeps as settings, after an erasure of the person.</summary>
public sealed class ErasureSettingTests
{
    private const string Id = SharedPlatformIdFixture.SharedId;
    private static readonly DateTime BannedAt = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    [Fact]
    public async Task A_ban_mark_stays_without_name_and_words_and_the_trust_level_goes()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        string ban = PersonConfigKeys.Ban(AuthEnums.Platform.Twitch, Id);
        string namesake = PersonConfigKeys.Ban(AuthEnums.Platform.Kick, Id);
        string trust = PersonConfigKeys.Trust(AuthEnums.Platform.Twitch, Id);
        Seed(people, ban, BanRecords.Write(BanOf("Twitch Name", "Some Moderator")));
        Seed(people, namesake, BanRecords.Write(BanOf("Kick Name", "Some Moderator")));
        Seed(people, trust, "regular");

        await EraseAsync(people);

        BanRecords
            .Read(await ValueOfAsync(people, ban))
            .Should()
            .Be(new BanEntry(Id, "", "", null, "", "Some Moderator", BannedAt));
        BanRecords
            .Read(await ValueOfAsync(people, namesake))!
            .DisplayName.Should()
            .Be("Kick Name", "the same number on Kick is somebody else");
        (await people.Db.Configurations.AnyAsync(setting => setting.Key == trust))
            .Should()
            .BeFalse();
    }

    [Fact]
    public async Task A_ban_the_person_made_loses_their_name_and_keeps_the_banned_one()
    {
        using SharedPlatformIdFixture people = await SharedPlatformIdFixture.CreateAsync();
        string ban = PersonConfigKeys.Ban(AuthEnums.Platform.Twitch, "777");
        Seed(
            people,
            ban,
            BanRecords.Write(BanOf("Banned Name", SharedPlatformIdFixture.TwitchLogin))
        );

        await EraseAsync(people);

        BanEntry stored = BanRecords.Read(await ValueOfAsync(people, ban))!;
        stored.BannedBy.Should().Be("erased");
        stored.DisplayName.Should().Be("Banned Name");
    }

    private static BanEntry BanOf(string name, string bannedBy) =>
        new(Id, name, name, "https://example.com/face.png", "their words", bannedBy, BannedAt);

    private static void Seed(SharedPlatformIdFixture people, string key, string value) =>
        people.Db.Configurations.Add(
            new()
            {
                BroadcasterId = SharedPlatformIdFixture.Channel,
                Key = key,
                Value = value,
            }
        );

    private static async Task EraseAsync(SharedPlatformIdFixture people)
    {
        await people.Db.SaveChangesAsync();
        Result<ErasureRequestDto> erased = await people
            .Erasure(TimeProvider.System)
            .RequestErasureAsync(new(people.TwitchPerson, null, "self_service", "deployment"));
        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        people.Db.ChangeTracker.Clear();
    }

    private static Task<string?> ValueOfAsync(SharedPlatformIdFixture people, string key) =>
        people
            .Db.Configurations.Where(setting => setting.Key == key)
            .Select(setting => setting.Value)
            .SingleAsync();
}
